using System;
using System.Collections.Generic;
using System.Diagnostics;
using FM.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PotentialProject.G1
{
    internal sealed class ProbeController : IDisposable
    {
        private RunSpec run;
        private readonly BepInEx.Logging.ManualLogSource log;
        private readonly MatchUiCapture capture;
        private readonly WorldSession matchWorld = new WorldSession();
        private readonly BindingTrace trace = new BindingTrace();
        private ManagedWorldObserver observer;
        private DiagnosticReport report;
        private MatchIdentityProbe probe;
        private IEnumerator<int> pending;
        private Stopwatch batch;
        private long worldGeneration;
        private long matchGeneration;
        private int lastFrame = -1;
        private string readiness;
        private bool released;

        public ProbeController(RunSpec spec, BepInEx.Logging.ManualLogSource logger)
        {
            run = spec;
            log = logger;
            capture = new MatchUiCapture();
        }

        public void Update()
        {
            if (run == null || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            trace.MarkFrame(lastFrame);
            try
            {
                if (observer == null) observer = new ManagedWorldObserver();
                if (report == null)
                {
                    Observe();
                    var status = MatchIdentityProbe.ReadyState(capture);
                    if (status == "ready_candidate" && !matchWorld.Ready) status = "match_world_not_ready";
                    if (status != readiness)
                    {
                        readiness = status;
                        log.LogInfo("G1 match UI readiness: " + status);
                    }
                    var keyboard = Keyboard.current;
                    if (keyboard == null || !keyboard.ctrlKey.isPressed || !keyboard.shiftKey.isPressed ||
                        !keyboard.f7Key.wasPressedThisFrame) return;
                    Start();
                }
                else report.FrameMs.Add(Time.unscaledDeltaTime * 1000d);

                if (pending == null) return;
                if (!Continuous()) { Finish("match_context_invalidated"); return; }
                if (OverBudget()) { Finish("match_identity_budget_exceeded"); return; }
                bool waiting = pending.MoveNext();
                if (!Continuous()) { Finish("match_context_invalidated"); return; }
                if (OverBudget()) { Finish("match_identity_budget_exceeded"); return; }
                if (!waiting) Finish(probe.Outcome);
            }
            catch (Exception ex)
            {
                if (report != null) Finish("match_identity_exception:" + ex.GetType().Name);
                else
                {
                    log.LogError("G1 match observer stopped: " + ex.GetType().Name);
                    Dispose();
                }
            }
        }

        private void Start()
        {
            batch = Stopwatch.StartNew();
            report = new DiagnosticReport
            {
                Track = run.Track,
                ExpectedGameDate = run.GameDate,
                MatchIdentity = new MatchIdentityResult
                {
                    CaptureCount = capture.Policy.CaptureCount,
                    HookStatus = capture.Status
                }
            };
            report.Experiments["P0"] = "blocked_match_identity_only";
            report.Experiments["P1"] = "blocked_match_identity_only";
            report.Experiments["P2"] = "blocked_match_identity_only";
            if (readiness != "ready_candidate" || !matchWorld.Ready)
            {
                Finish(readiness == "ready_candidate" ? "match_world_not_ready" : readiness);
                return;
            }
            worldGeneration = observer.World.Generation;
            matchGeneration = matchWorld.Generation;
            report.BatchGeneration = matchGeneration;
            report.ObservedGameDate = observer.ReadDate("game.CurrentGameDate");
            if (report.ObservedGameDate != MatchIdentity.Date || !Continuous())
            {
                Finish("match_date_or_context_unverified");
                return;
            }
            probe = new MatchIdentityProbe(capture, trace, Continuous, report.MatchIdentity);
            pending = probe.Run(report.ObservedGameDate).GetEnumerator();
        }

        private void Observe()
        {
            long start = Stopwatch.GetTimestamp();
            observer.Observe();
            var manager = MultiplayerManager.Instance;
            var scene = SceneManager.GetActiveScene();
            var ui = capture.Ui;
            bool ready = capture.Available && ui != null && ui.isActiveAndEnabled &&
                observer.LoadingClosed && observer.Bindings != null && manager != null &&
                (manager.GameState == GameState.Match ||
                    manager.GameState == GameState.GameWorld && !capture.Playback.MatchKickedOff) &&
                scene.IsValid() && scene.isLoaded;
            matchWorld.Observe(ready, scene.handle, ui == null ? 0 : ui.GetInstanceID(), Time.frameCount);
            if (report != null) report.ObserverMaxMs = Math.Max(report.ObserverMaxMs,
                (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
        }

        private bool Continuous()
        {
            Observe();
            return matchWorld.Continues(matchGeneration) && observer.World.Generation == worldGeneration;
        }

        private bool OverBudget() =>
            batch.ElapsedMilliseconds >= MatchIdentity.BatchMs;

        private void Finish(string outcome)
        {
            try
            {
                if (report.BatchGeneration.HasValue)
                {
                    try
                    {
                        if (!Continuous() || (probe != null && !probe.Current()) ||
                            observer.ReadDate("game.CurrentGameDate") != run.GameDate || !Continuous())
                            outcome = "match_context_invalidated";
                    }
                    catch (Exception) { outcome = "match_context_unverified_at_publication"; }
                }
                report.FinalGeneration = matchWorld.Generation;
                bool contextKnown = report.BatchGeneration.HasValue &&
                    !outcome.StartsWith("match_context_", StringComparison.Ordinal);
                report.EvidenceGrade = !contextKnown ? "E0" : observer.Evidence.HasCandidate ? "E2" : "E1";
                report.LoadCandidates.AddRange(observer.Observations);
                report.DroppedObservations = observer.DroppedObservations;
                report.MatchIdentity.HookStatus = capture.Status;
                report.MatchIdentity.CaptureCount = capture.Policy.CaptureCount;
                Release();
                report.BindingEvents = trace.Snapshot();
                report.DroppedBindingEvents = trace.Dropped;
                report.BindingCleanupFailed = trace.CleanupFailed;
                if (outcome == "match_identity_verified" && OverBudget()) outcome = "match_identity_budget_exceeded";
                if (trace.Dropped != 0) outcome = "match_trace_incomplete";
                report.Outcome = trace.CleanupFailed ? "cleanup_failed" : outcome;
                report.Experiments[MatchIdentity.Track] = report.Outcome;
                report.BatchMs = batch.Elapsed.TotalMilliseconds;
                RunSpec.CheckDirectory(run.Directory);
                log.LogInfo("G1 diagnostic output " + report.Write(run.Directory));
            }
            catch (Exception ex) { log.LogError("G1 output failed: " + ex.GetType().Name); }
            finally { Dispose(); }
        }

        private void Release()
        {
            if (released) return;
            released = true;
            var iterator = pending;
            pending = null;
            try { iterator?.Dispose(); }
            catch (Exception ex) { trace.Add("match_probe", "cleanup_failed", ex.GetType().Name); }
            probe = null;
            var world = observer;
            observer = null;
            try { world?.Dispose(); }
            catch (Exception ex) { trace.Add("world_observer", "cleanup_failed", ex.GetType().Name); }
            try
            {
                capture.Dispose();
                if (report != null) report.MatchIdentity.HookCleanupCompleted = true;
            }
            catch (Exception ex)
            {
                trace.Add("match_hooks", "cleanup_failed", ex.GetType().Name);
                log.LogError("G1 match hook cleanup failed: " + ex.GetType().Name);
            }
        }

        public void Dispose()
        {
            if (run == null) return;
            run = null;
            Release();
        }
    }
}
