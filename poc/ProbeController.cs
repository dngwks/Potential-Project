using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PotentialProject.G1
{
    internal sealed class ProbeController : IDisposable
    {
        private RunSpec run;
        private readonly BepInEx.Logging.ManualLogSource log;
        private ManagedWorldObserver observer;
        private DiagnosticReport report;
        private Stopwatch batch;
        private long generation;
        private readonly BindingTrace trace = new BindingTrace();
        private int nextCase;
        private int startFrame;
        private int lastCaseFrame = -1;

        public ProbeController(RunSpec spec, BepInEx.Logging.ManualLogSource logger)
        {
            run = spec;
            log = logger;
        }

        public void Update()
        {
            if (run == null) return;
            int frame = Time.frameCount;
            trace.MarkFrame(frame);
            try
            {
                if (observer == null) observer = new ManagedWorldObserver();
                if (report == null)
                {
                    Observe();
                    var keyboard = Keyboard.current;
                    if (keyboard == null || !keyboard.ctrlKey.isPressed || !keyboard.shiftKey.isPressed ||
                        !keyboard.f7Key.wasPressedThisFrame) return;
                    StartBatch(frame);
                    return;
                }

                if (frame == lastCaseFrame) return;
                lastCaseFrame = frame;
                report.FrameMs.Add(Time.unscaledDeltaTime * 1000d);
                if (!Continuous()) { Finish("context_invalidated"); return; }
                if (OverBudget(frame)) { Finish("p0_budget_exceeded"); return; }

                var result = new ScalarControlResult();
                report.ScalarControls.Add(result);
                var timer = Stopwatch.StartNew();
                bool passed;
                try { passed = ScalarControls.Run(nextCase++, observer.Bindings, trace, Continuous, result); }
                finally { result.ElapsedMs = timer.Elapsed.TotalMilliseconds; }
                if (!Continuous()) { Finish("context_invalidated"); return; }
                if (OverBudget(frame)) { Finish("p0_budget_exceeded"); return; }
                if (!passed) { Finish("p0_control_failed"); return; }
                if (nextCase == ScalarControls.Count) Finish("p0_passed");
            }
            catch (Exception ex)
            {
                if (report != null) Finish("p0_exception:" + ex.GetType().Name);
                else
                {
                    log.LogError("G1 observation stopped: " + ex.GetType().Name);
                    Stop();
                }
            }
        }

        private bool OverBudget(int frame) =>
            frame - startFrame > ScalarControls.MaxFrames || batch.ElapsedMilliseconds >= ScalarControls.MaxMs;

        private void StartBatch(int frame)
        {
            startFrame = frame;
            batch = Stopwatch.StartNew();
            report = new DiagnosticReport { Track = run.Track, ExpectedGameDate = run.GameDate };
            report.Experiments["P1"] = "blocked_p0_only";
            report.Experiments["P2"] = "blocked_p0_only";
            report.ObservedGameDate = observer.World.Ready ? observer.ReadDate("game.CurrentGameDate") : null;
            try { report.DateCreatedAuxiliary = observer.ReadDate("game.DateCreated"); }
            catch (Exception) { /* Auxiliary evidence does not authorize a batch. */ }

            if (!P0Policy.Allows(run.Track) || !observer.World.Ready || report.ObservedGameDate != run.GameDate)
            {
                Finish("world_or_game_date_unverified");
                return;
            }
            generation = observer.World.Generation;
            report.BatchGeneration = generation;
        }

        private void Observe()
        {
            long start = Stopwatch.GetTimestamp();
            observer.Observe();
            if (report != null)
                report.ObserverMaxMs = Math.Max(report.ObserverMaxMs,
                    (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
        }

        private bool Continuous()
        {
            Observe();
            return observer.World.Continues(generation);
        }

        private void Finish(string outcome)
        {
            try
            {
                if (report.BatchGeneration.HasValue)
                {
                    try
                    {
                        if (!Continuous() || observer.ReadDate("game.CurrentGameDate") != run.GameDate || !Continuous())
                            outcome = "context_invalidated";
                    }
                    catch (Exception) { outcome = "context_unverified_at_publication"; }
                }
                report.FinalGeneration = observer.World.Generation;
                report.EvidenceGrade = outcome == "context_invalidated" || outcome == "context_unverified_at_publication"
                    ? "E0" : observer.Evidence.Grade(observer.World);
                report.LoadCandidates.AddRange(observer.Observations);
                report.DroppedObservations = observer.DroppedObservations;
                DisposeObserver();
                report.BindingEvents = trace.Snapshot();
                report.DroppedBindingEvents = trace.Dropped;
                report.BindingCleanupFailed = trace.CleanupFailed;
                if (outcome == "p0_passed" && OverBudget(Time.frameCount)) outcome = "p0_budget_exceeded";
                if (outcome == "p0_passed" && trace.Dropped != 0) outcome = "p0_trace_incomplete";
                report.Outcome = trace.CleanupFailed ? "cleanup_failed" : outcome;
                report.Experiments["P0"] = report.Outcome;
                report.BatchMs = batch.Elapsed.TotalMilliseconds;
                RunSpec.CheckDirectory(run.Directory);
                log.LogInfo("G1 diagnostic output " + report.Write(run.Directory));
            }
            catch (Exception ex) { log.LogError("G1 output failed: " + ex.GetType().Name); }
            finally { Stop(); }
        }

        private void DisposeObserver()
        {
            var current = observer;
            observer = null;
            try { current?.Dispose(); }
            catch (Exception ex) { trace.Add("world_observer", "cleanup_failed", ex.GetType().Name); }
        }

        private void Stop()
        {
            run = null;
            DisposeObserver();
        }

        public void Dispose() => Stop();
    }
}
