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
        private long generation;
        private readonly BindingTrace trace = new BindingTrace();
        private IPlayerReferenceSource roster;
        private IPlayerReferenceSource constructed;
        private PlayerReferenceLease natural;
        private PlayerReferenceLease comparison;
        private PlayerReferenceLease activeReference;
        private int rosterCount;
        private int nextRow;
        private int rosterWaitFrames;
        private Stopwatch rosterTimer;
        private Stopwatch scanTimer;
        private string experiment;
        private ReadMode mode;

        public ProbeController(RunSpec spec, BepInEx.Logging.ManualLogSource logger)
        {
            run = spec;
            log = logger;
        }

        public void Update()
        {
            if (run == null) return;
            trace.MarkFrame(Time.frameCount);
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
                if (!Continuous()) { Finish("context_invalidated"); return; }
                if (experiment == "1" && scanTimer != null && scanTimer.ElapsedMilliseconds >= 15000)
                {
                    report.Experiments["1"] = "roster_scan_timeout";
                    Finish("positive_control_unavailable");
                    return;
                }
                if (active != null)
                {
                    active.Tick();
                    if (!active.Finished) return;
                    var result = active.Result;
                    var fatal = active.StopBatch;
                    bool scanMismatch = experiment == "1" && result.Status == "uid_mismatch";
                    SaveProbe();
                    if (fatal && (!scanMismatch || result.Reason != null)) { Finish(result.Reason ?? result.Status); return; }
                    Advance(result);
                    return;
                }
                FindRosterCandidate();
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
            mode = run.Mode == "Immediate" ? ReadMode.Immediate : ReadMode.Wait;
            if (!RunBindingControl()) { Finish("binding_control_failed"); return; }
            if (!Continuous()) { Finish("context_invalidated"); return; }
            roster = new FmRosterReferenceSource(observer.Bindings, run.RosterPath, run.ReferenceContext,
                trace, () => observer.World.Continues(generation));
            experiment = "1";
            rosterTimer = Stopwatch.StartNew();
        }

        private bool RunBindingControl()
        {
            const int scalar = 731;
            using (var probe = new ProbeBindings(observer.Bindings, trace))
            {
                var publication = probe.SetChecked("controlValue", SI.Core.TypedValue.Create(scalar),
                    value => FmSource.ReadNumber(value, FieldKind.Count).Value is long raw && raw == scalar);
                report.Experiments["0_set"] = publication;
                if (publication != "readback_match")
                {
                    report.Experiments["0"] = "failed";
                    return false;
                }
                using (var positive = probe.Bind("controlValue"))
                using (var negative = probe.Bind("controlMissing"))
                {
                    bool matches = FmSource.ReadNumber(positive.Get(), FieldKind.Count).Value is long raw && raw == scalar;
                    negative.Get();
                    report.Experiments["0_positive"] = matches ? "scalar_match" : positive.LastState;
                    report.Experiments["0_negative"] = negative.LastState;
                    bool passed = BindingControl.Passes(publication, matches, negative.LastState);
                    report.Experiments["0"] = passed ? "passed" : "failed";
                    return passed;
                }
            }
        }

        private void FindRosterCandidate()
        {
            if (rosterCount == 0)
            {
                int count = roster.Count();
                if (count == -1 && mode == ReadMode.Wait && rosterWaitFrames++ < 6 && rosterTimer.ElapsedMilliseconds < 250)
                    return;
                if (count <= 0 || count > FmRosterReferenceSource.MaxRows)
                {
                    report.Experiments["1"] = count == -2 ? "roster_invalid" : count == -1 ? "roster_not_ready" :
                        count == 0 ? "roster_empty" : "roster_limit";
                    Finish("positive_control_unavailable");
                    return;
                }
                rosterCount = count;
                scanTimer = Stopwatch.StartNew();
            }

            if (nextRow == rosterCount || scanTimer.ElapsedMilliseconds >= 15000)
            {
                report.Experiments["1"] = nextRow == rosterCount ? "target_not_identified_in_candidate_roster" : "roster_scan_timeout";
                Finish("positive_control_unavailable");
                return;
            }
            var candidate = roster.At(nextRow++);
            if (candidate != null) StartProbe(candidate, true);
        }

        private void StartProbe(PlayerReferenceLease reference, bool identityOnly)
        {
            activeReference = reference;
            active = new PlayerProbe(new FmSource(observer.Bindings, reference, trace), mode,
                run.Target.Uid, "approved_control", () => Continuous() && reference.IsCurrent() &&
                    (natural == null || natural.IsCurrent()),
                expected: run.Target, identityOnly: identityOnly, selection: identityOnly ? null : run.Selection);
        }

        private void Advance(PlayerResult result)
        {
            if (experiment == "1")
            {
                if (result.Status != "identity_verified")
                {
                    activeReference.Dispose();
                    activeReference = null;
                    if (result.ReturnedUid == run.Target.Uid)
                    {
                        report.Experiments["1"] = result.Status;
                        Finish("positive_control_unverified");
                    }
                    return;
                }
                if (!roster.Validate()) { Finish("roster_changed"); return; }
                natural = activeReference;
                report.Experiments["1"] = "identity_verified";
                experiment = "2";
                constructed = new UidConstructedReferenceSource(run.Target.Uid, natural.Context,
                    () => observer.World.Continues(generation));
                comparison = constructed.At(0);
                try { StartProbe(comparison, true); }
                catch (BindingPublicationException ex) when (ex.Message == "readback_mismatch" && !trace.CleanupFailed)
                {
                    var failed = new PlayerResult { RequestedUid = run.Target.Uid, Status = ex.Message };
                    report.Probes.Add(new ProbeObservation
                    {
                        Experiment = "2", ReferenceSource = comparison.Source, ReferenceContext = comparison.Context,
                        Mode = mode.ToString(), Result = failed
                    });
                    Advance(failed);
                }
                return;
            }
            if (experiment == "2")
            {
                report.Experiments["2"] = result.Status;
                if (result.StageStatuses.TryGetValue("uid", out var uidStatus) && uidStatus == "invalid_key")
                {
                    Finish("comparison_key_invalid");
                    return;
                }
                comparison.Dispose();
                comparison = null;
                constructed.Dispose();
                constructed = null;
                if (!ReferenceExperimentGate.MayReadStats(report.Experiments["0"] == "passed",
                    report.Experiments["1"] == "identity_verified", natural.IsCurrent() && roster.Validate(),
                    result.Status == "uid_mismatch"))
                {
                    Finish("reference_comparison_blocked");
                    return;
                }
                if (run.Selection == null)
                {
                    report.Experiments["3"] = "scope_selection_required";
                    Finish("identity_diagnostic_complete");
                    return;
                }
                experiment = "3";
                StartProbe(natural, false);
                return;
            }
            report.Experiments["3"] = result.Status;
            Finish("diagnostic_complete");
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
            if (experiment == "1" && active.Result.Status == "uid_mismatch")
            {
                active.Result.ReturnedUid = null;
                active.Result.Status = "roster_entry_not_target";
            }
            report.Probes.Add(new ProbeObservation
            {
                Mode = mode.ToString(), Experiment = experiment, ReferenceSource = activeReference?.Source,
                ReferenceContext = activeReference?.Context, Calls = active.Calls, WaitFrames = active.WaitFrames,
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
                        if (!Continuous() || (natural != null && (!natural.IsCurrent() || !roster.Validate())) ||
                            observer.ReadDate("game.CurrentGameDate") != run.GameDate || !Continuous())
                            outcome = "context_invalidated";
                    }
                    catch (Exception) { outcome = "context_unverified_at_publication"; }
                }
                ReleaseReferences();
                report.BindingEvents = trace.Snapshot();
                report.DroppedBindingEvents = trace.Dropped;
                report.BindingCleanupFailed = trace.CleanupFailed;
                report.Outcome = trace.CleanupFailed ? "cleanup_failed" : outcome;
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

        private void ReleaseReferences()
        {
            foreach (var item in new IDisposable[] { activeReference, natural, comparison, constructed, roster })
            {
                try { item?.Dispose(); }
                catch (Exception ex)
                {
                    trace.Add("reference_source", "cleanup_failed", ex.GetType().Name);
                    log.LogError("G1 reference cleanup failed: " + ex.GetType().Name);
                }
            }
            activeReference = null;
            natural = null;
            comparison = null;
            constructed = null;
            roster = null;
        }

        private void Stop()
        {
            run = null;
            try { active?.Dispose(); }
            catch (Exception ex) { log?.LogError("G1 binding cleanup failed: " + ex.GetType().Name); }
            finally
            {
                active = null;
                ReleaseReferences();
                try { observer?.Dispose(); }
                catch (Exception ex) { log?.LogError("G1 subscription cleanup failed: " + ex.GetType().Name); }
                observer = null;
            }
        }

        public void Dispose() => Stop();
    }
}
