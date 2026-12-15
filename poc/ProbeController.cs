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
                if (!waiting) { Finish(probe.Outcome); return; }
                if (!Continuous()) { Finish("match_context_invalidated"); return; }
                if (OverBudget()) { Finish("match_identity_budget_exceeded"); return; }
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
            probe = new MatchIdentityProbe(capture, trace, Continuous, report.MatchIdentity);
            pending = probe.Run().GetEnumerator();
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
                var identity = report.MatchIdentity;
                identity.FirstStopReason = outcome == "match_identity_verified" ? null : outcome;
                identity.FinalContinuity = "not_checked";
                if (report.BatchGeneration.HasValue)
                {
                    try
                    {
                        identity.FinalContinuity = Continuous() &&
                            (probe == null || probe.Current() && probe.PersistentIdentityCurrent()) && Continuous()
                            ? "continued" : "changed";
                    }
                    catch (Exception) { identity.FinalContinuity = "unverified"; }
                }
                report.FinalGeneration = matchWorld.Generation;
                bool contextKnown = identity.FinalContinuity == "continued";
                bool overBudget = OverBudget();

                // Sample the old date path for diagnosis only, after the required reads and checks.
                if (contextKnown)
                {
                    try
                    {
                        report.ObservedGameDate = observer.ReadDate("game.CurrentGameDate", trace);
                        identity.WorldDateStatus = report.ObservedGameDate == null ? "unavailable" : "observed";
                    }
                    catch (Exception ex) { identity.WorldDateStatus = "observation_failed:" + ex.GetType().Name; }
                }
                else identity.WorldDateStatus = "not_checked";
                report.EvidenceGrade = !contextKnown ? "E0" : observer.Evidence.HasCandidate ? "E2" : "E1";
                report.LoadCandidates.AddRange(observer.Observations);
                report.DroppedObservations = observer.DroppedObservations;
                report.MatchIdentity.HookStatus = capture.Status;
                report.MatchIdentity.CaptureCount = capture.Policy.CaptureCount;
                Release();
                report.BindingEvents = trace.Snapshot();
                report.DroppedBindingEvents = trace.Dropped;
                report.BindingCleanupFailed = trace.CleanupFailed;
                identity.CleanupStatus = trace.CleanupFailed ? "failed" : "completed";
                if (outcome == "match_identity_verified" && overBudget) outcome = "match_identity_budget_exceeded";
                report.Outcome = MatchIdentity.FinalOutcome(outcome, identity.FinalContinuity,
                    trace.CleanupFailed, trace.Dropped != 0);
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
