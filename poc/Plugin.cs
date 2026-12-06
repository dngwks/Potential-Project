using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PotentialProject.G1
{
    [BepInPlugin("potentialproject.g1", "Potential Project G1", "0.1.0")]
    public sealed class Plugin : BasePlugin
    {
        public override void Load()
        {
            var directory = Environment.GetEnvironmentVariable("POTENTIAL_PROJECT_G1");
            if (string.IsNullOrWhiteSpace(directory)) return;
            try
            {
                BuildGuard.VerifyBuild(Paths.GameRootPath);
                var run = RunSpec.Load(directory);
                AddComponent<ProbeBehaviour>().Configure(run, Log);
                Log.LogInfo("G1 A/B observer configured. Ctrl+Shift+F7 requests one diagnostic report.");
            }
            catch (Exception ex)
            {
                Log.LogError("G1 startup blocked: " + ex.GetType().Name);
            }
        }
    }

    public sealed class RunSpec
    {
        public string Track { get; set; }
        public string GameDate { get; set; }
        public string Mode { get; set; }
        internal string Directory { get; private set; }

        internal static RunSpec Load(string path)
        {
            if (!Path.IsPathFullyQualified(path))
                throw new InvalidOperationException("absolute_output_directory_required");
            path = Path.GetFullPath(path);
            string game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Paths.GameRootPath));
            if (path.Equals(game, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(game + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("output_inside_game");
            CheckDirectory(path);
            var result = JsonSerializer.Deserialize<RunSpec>(File.ReadAllText(Path.Combine(path, "g1-run.json")));
            if (result == null || (result.Track != "A" && result.Track != "B") ||
                (result.Track == "B" && result.Mode != "Immediate" && result.Mode != "Wait" && result.Mode != "Both") ||
                !DateTime.TryParseExact(result.GameDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _))
                throw new InvalidOperationException("track_mode_and_date_required");
            string diagnostic = Path.Combine(path, "diagnostic-only");
            System.IO.Directory.CreateDirectory(diagnostic);
            CheckDirectory(diagnostic);
            result.Directory = diagnostic;
            return result;
        }

        internal static void CheckDirectory(string path)
        {
            for (var parent = new DirectoryInfo(path); parent != null; parent = parent.Parent)
            {
                if (!parent.Exists || (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("output_directory_missing_or_redirected");
            }
        }
    }

    public sealed class ProbeBehaviour : MonoBehaviour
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

        public ProbeBehaviour(IntPtr pointer) : base(pointer) { }

        internal void Configure(RunSpec spec, BepInEx.Logging.ManualLogSource logger)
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

        public void OnDestroy() => Stop();
    }
}
