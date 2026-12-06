using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PotentialProject.G1
{
    internal sealed class ProbeController : IDisposable
    {
        private RunSpec run;
        private BepInEx.Logging.ManualLogSource log;
        private ManagedWorldObserver observer;
        private DiagnosticReport report;
        private PlayerProbe active;
        private Stopwatch batch;
        private readonly Queue<(string Name, int Uid, ReadMode Mode)> pending =
            new Queue<(string, int, ReadMode)>();
        private long generation;

        public ProbeController(RunSpec spec, BepInEx.Logging.ManualLogSource logger)
        {
            run = spec;
            log = logger;
        }

        public void Update()
        {
            if (run == null) return;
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

                report.FrameMs.Add(Time.unscaledDeltaTime * 1000d);
                if (active != null)
                {
                    active.Tick();
                    if (!active.Finished) return;
                    bool stop = active.StopBatch;
                    string status = active.Result.Status;
                    SaveProbe();
                    if (stop) Finish(status);
                    return;
                }

                if (!Continuous()) { Finish("context_invalidated"); return; }
                if (pending.Count == 0) { Finish("diagnostic_complete"); return; }
                var request = pending.Dequeue();
                currentMode = request.Mode;
                active = new PlayerProbe(new FmSource(observer.Bindings, request.Uid), request.Mode,
                    request.Uid, request.Name, Continuous);
            }
            catch (Exception ex)
            {
                if (report == null)
                {
                    log.LogError("G1 observation stopped: " + ex.GetType().Name);
                    Stop();
                }
                else
                {
                    Finish("query_failed:" + ex.GetType().Name);
                }
            }
        }

        private ReadMode currentMode;

        private void StartBatch()
        {
            batch = Stopwatch.StartNew();
            report = new DiagnosticReport { Track = run.Track, ExpectedGameDate = run.GameDate };
            report.ObservedGameDate = observer.World.Ready ? observer.ReadDate("game.CurrentGameDate") : null;
            try { report.DateCreatedAuxiliary = observer.ReadDate("game.DateCreated"); }
            catch (Exception) { /* An auxiliary field cannot authorize or block a batch. */ }

            if (run.Track == "A") { Finish("load_candidates_only"); return; }
            if (!observer.World.Ready || report.ObservedGameDate != run.GameDate)
            {
                Finish("world_or_game_date_unverified");
                return;
            }
            generation = observer.World.Generation;
            report.BatchGeneration = generation;
            if (run.Mode != "Wait") Enqueue(ReadMode.Immediate);
            if (run.Mode != "Immediate") Enqueue(ReadMode.Wait);
        }

        private void Enqueue(ReadMode mode)
        {
            var known = Collector.Targets(null, null, null);
            pending.Enqueue((Collector.Names[0], known[0].Value, mode));
            pending.Enqueue((Collector.Names[2], known[2].Value, mode));
        }

        private void Observe()
        {
            long start = Stopwatch.GetTimestamp();
            observer.Observe();
            var ms = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
            if (report != null) report.ObserverMaxMs = Math.Max(report.ObserverMaxMs, ms);
        }

        private bool Continuous()
        {
            Observe();
            return observer.World.Continues(generation);
        }

        private void SaveProbe()
        {
            report.Probes.Add(new ProbeObservation
            {
                Mode = currentMode.ToString(), Calls = active.Calls, WaitFrames = active.WaitFrames,
                MaxStepMs = active.MaxStepMs, MaxFieldReadMs = active.MaxFieldReadMs, Result = active.Result
            });
            active = null;
            using (var process = Process.GetCurrentProcess())
                report.PeakWorkingSetBytes = Math.Max(report.PeakWorkingSetBytes, process.WorkingSet64);
        }

        private void Finish(string outcome)
        {
            try
            {
                if (active != null)
                {
                    try { active.Dispose(); }
                    catch (Exception ex) { outcome = "cleanup_failed:" + ex.GetType().Name; }
                    SaveProbe();
                }
                if (report.BatchGeneration.HasValue)
                {
                    try
                    {
                        if (!Continuous() || observer.ReadDate("game.CurrentGameDate") != run.GameDate || !Continuous())
                            outcome = "context_invalidated";
                    }
                    catch (Exception) { outcome = "context_unverified_at_publication"; }
                }
                report.Outcome = outcome;
                report.FinalGeneration = observer.World.Generation;
                report.EvidenceGrade = outcome == "context_invalidated" || outcome == "context_unverified_at_publication"
                    ? "E0" : observer.Evidence.Grade(observer.World);
                report.LoadCandidates.AddRange(observer.Observations);
                report.DroppedObservations = observer.DroppedObservations;
                report.BatchMs = batch.Elapsed.TotalMilliseconds;
                RunSpec.CheckDirectory(run.Directory);
                var io = Stopwatch.StartNew();
                var filename = report.Write(run.Directory);
                log.LogInfo("G1 diagnostic output " + filename + " (" + io.Elapsed.TotalMilliseconds + " ms write).");
            }
            catch (Exception ex)
            {
                log.LogError("G1 output failed: " + ex.GetType().Name);
            }
            finally { Stop(); }
        }

        private void Stop()
        {
            run = null;
            try { active?.Dispose(); }
            catch (Exception ex) { log?.LogError("G1 binding cleanup failed: " + ex.GetType().Name); }
            finally
            {
                active = null;
                try { observer?.Dispose(); }
                catch (Exception ex) { log?.LogError("G1 subscription cleanup failed: " + ex.GetType().Name); }
                observer = null;
            }
        }

        public void Dispose() => Stop();
    }
}
