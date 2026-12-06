using System;
using System.Diagnostics;
using System.Collections.Generic;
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
        private P1Probe probe;
        private IEnumerator<int> steps;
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
                    StartBatch();
                    return;
                }

                if (frame == lastCaseFrame) return;
                lastCaseFrame = frame;
                report.FrameMs.Add(Time.unscaledDeltaTime * 1000d);
                if (!Continuous()) { Finish("context_invalidated"); return; }
                if (OverBudget()) { Finish("p1_budget_exceeded"); return; }

                bool pending = steps.MoveNext();
                if (!Continuous()) { Finish("context_invalidated"); return; }
                if (OverBudget()) { Finish("p1_budget_exceeded"); return; }
                if (trace.CleanupFailed || trace.Dropped != 0) { Finish("p1_trace_incomplete"); return; }
                if (!pending) Finish(probe.Outcome);
            }
            catch (Exception ex)
            {
                if (report != null) Finish("p1_exception:" + ex.GetType().Name);
                else
                {
                    log.LogError("G1 observation stopped: " + ex.GetType().Name);
                    Stop();
                }
            }
        }

        private bool OverBudget() => batch.ElapsedMilliseconds >= P1Identity.TotalMs;

        private void StartBatch()
        {
            batch = Stopwatch.StartNew();
            report = new DiagnosticReport { Track = run.Track, ExpectedGameDate = run.GameDate };
            report.Experiments["P0"] = "prior_run_only";
            report.Experiments["P2"] = "blocked_p1_only";
            report.ObservedGameDate = observer.World.Ready ? observer.ReadDate("game.CurrentGameDate") : null;
            try { report.DateCreatedAuxiliary = observer.ReadDate("game.DateCreated"); }
            catch (Exception) { /* Auxiliary evidence does not authorize a batch. */ }

            if (!P1Identity.Allows(run.Track, run.GameDate) || !observer.World.Ready || report.ObservedGameDate != run.GameDate)
            {
                Finish("world_or_game_date_unverified");
                return;
            }
            generation = observer.World.Generation;
            report.BatchGeneration = generation;
            report.Identity = new P1Result();
            probe = new P1Probe(observer.Bindings, trace, Continuous, report.Identity);
            steps = probe.Run().GetEnumerator();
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
                DisposeSteps();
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
                if (outcome.StartsWith("p1_", StringComparison.Ordinal) && OverBudget()) outcome = "p1_budget_exceeded";
                if (trace.Dropped != 0) outcome = "p1_trace_incomplete";
                report.Outcome = trace.CleanupFailed ? "cleanup_failed" : outcome;
                report.Experiments["P1"] = report.Outcome;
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

        private void DisposeSteps()
        {
            var current = steps;
            steps = null;
            try { current?.Dispose(); }
            catch (Exception ex) { trace.Add("p1", "cleanup_failed", ex.GetType().Name); }
        }

        private void Stop()
        {
            run = null;
            DisposeSteps();
            DisposeObserver();
        }

        public void Dispose() => Stop();
    }
}
