using System;
using System.Linq;
using System.Text.Json;
using PotentialProject.G1;

internal static class DiagnosticTests
{
    private const int KnownUid = 2000386941;

    private static void MatchIdentityOffline(Action<bool, string> check)
    {
        check(MatchIdentity.Allows("MatchIdentity", "2026-12-12") &&
            new[] { "P0", "P1", "P2", null }.All(track => !MatchIdentity.Allows(track, "2026-12-12")) &&
            !MatchIdentity.Allows("MatchIdentity", "2026-12-06"), "match track and scheduled date fixed");
        check(MatchIdentity.AllowsPhase(false, false, null) && MatchIdentity.AllowsPhase(true, true, 0) &&
            !MatchIdentity.AllowsPhase(true, false, 0) && !MatchIdentity.AllowsPhase(true, true, null) &&
            !MatchIdentity.AllowsPhase(true, true, 1), "match phase requires pre-kickoff or paused opening minute");
        check(MatchIdentity.FixtureMatches("2026-12-12", 605, 689) &&
            !MatchIdentity.FixtureMatches("2026-12-12", 689, 605) &&
            !MatchIdentity.FixtureMatches("2026-12-12", 605, null), "match date and both fixture sides required");
        check(MatchIdentity.FixtureStatus(null, 605, 689) == "fixture_date_unavailable" &&
            MatchIdentity.FixtureStatus("2026-12-11", 605, 689) == "fixture_date_mismatch",
            "match fixture missing and mismatched dates distinct");
        check(MatchIdentity.FixtureStatus(MatchIdentity.Date, 605, null) == "fixture_teams_unavailable" &&
            MatchIdentity.FixtureStatus(MatchIdentity.Date, 689, 605) == "fixture_teams_mismatch" &&
            MatchIdentity.FixtureStatus(MatchIdentity.Date, 605, 689) == "fixture_verified",
            "match fixture requires correct ordered clubs");
        check(MatchIdentity.PersistentIdentityContinues(null, "a") &&
            MatchIdentity.PersistentIdentityContinues("a", null) &&
            MatchIdentity.PersistentIdentityContinues("a", "a") &&
            !MatchIdentity.PersistentIdentityContinues("a", "b"), "optional match identity only rejects observed changes");
        check(MatchIdentity.FinalOutcome("fixture_date_unavailable", "changed", false, false) == "fixture_date_unavailable" &&
            MatchIdentity.FinalOutcome("match_identity_verified", "changed", false, false) == "match_context_invalidated" &&
            MatchIdentity.FinalOutcome("match_identity_verified", "continued", false, false) == "match_identity_verified",
            "publication preserves first failure and blocks success on actual continuity change");
        check(MatchIdentity.FinalOutcome("fixture_date_unavailable", "continued", true, false) == "cleanup_failed" &&
            MatchIdentity.FinalOutcome("match_identity_verified", "continued", false, true) == "match_trace_incomplete",
            "cleanup and trace failure block verified publication");
        var capture = new MatchCapturePolicy();
        check(!capture.Available, "match observation requires initialization callback");
        capture.Capture(false);
        capture.Capture(true);
        check(capture.Available && capture.CaptureCount == 2, "duplicate callback for same match is idempotent");
        capture.Capture(false);
        capture.Capture(true);
        check(!capture.Available, "different match callback irreversibly invalidates single-session capture");
        var closed = new MatchCapturePolicy();
        closed.Capture(false);
        closed.Invalidate();
        closed.Capture(true);
        check(!closed.Available, "late initialization cannot reopen shutdown capture");
        check(MatchIdentity.Verify(null, MatchIdentity.BirthDate) == "uid_unresolved" &&
            MatchIdentity.Verify(1, MatchIdentity.BirthDate) == "uid_mismatch" &&
            MatchIdentity.Verify(MatchIdentity.Uid, null) == "birth_date_unresolved",
            "raw player UID and independent date both required");
        check(MatchIdentity.Verify(MatchIdentity.Uid, "2007-04-05") == "birth_date_mismatch" &&
            MatchIdentity.Verify(MatchIdentity.Uid, MatchIdentity.BirthDate) == "match_identity_verified",
            "match identity accepts only exact UID and birth date");
        check(MatchIdentity.WaitAllowed(5, 249) && !MatchIdentity.WaitAllowed(6, 249) &&
            !MatchIdentity.WaitAllowed(5, 250) && MatchIdentity.BatchMs == 15000,
            "match identity wait and total budgets remain bounded");
        var report = new DiagnosticReport { MatchIdentity = new MatchIdentityResult() };
        check(JsonSerializer.Serialize(report).Contains("match_ui_assisted") &&
            !EvaluationInputBoundary.Allows(report.Schema, report.Usage, report.SourceStatus),
            "match identity output remains diagnostic only");
    }

    private static void P1Offline(Action<bool, string> check)
    {
        check(P1Identity.Allows("P1", "2027-06-21") &&
            new[] { "P0", "P2", "B", null }.All(track => !P1Identity.Allows(track, "2027-06-21")) &&
            !P1Identity.Allows("P1", "2027-06-22"), "P1 executable track and date fixed");
        check(P1Identity.MayWait(5, 249) && !P1Identity.MayWait(6, 249) &&
            !P1Identity.MayWait(0, 250) && P1Identity.TotalMs == 15000,
            "P1 wait and scan budgets do not expand");
        var report = new P1Result();
        var original = report.Original;
        original.UidRead = new ScalarRead { Status = "managed_null" };
        check(P1Identity.UidStatus(original) == "managed_null" && !original.ReturnedUid.HasValue,
            "P1 missing raw UID never uses expected UID");
        original.UidRead = new ScalarRead { Status = "decoded", Number = ScalarNumber.Floating(P1Identity.Uid) };
        check(P1Identity.UidStatus(original) == "uid_out_of_range_or_not_integer" && !original.ReturnedUid.HasValue,
            "P1 floating UID rejected");
        original.UidRead.Number = ScalarNumber.Unsigned((ulong)P1Identity.Uid + 1);
        check(P1Identity.UidStatus(original) == "uid_mismatch" && original.ReturnedUid == P1Identity.Uid + 1,
            "P1 mismatch preserves actual UID");
        original.UidRead.Number = ScalarNumber.Unsigned(P1Identity.Uid);
        check(P1Identity.UidStatus(original) == "uid_match" && P1Identity.Verify(original) == "birth_date_unresolved",
            "P1 actual UID alone cannot verify identity");
        original.BirthDate = "2007-10-14";
        check(P1Identity.Verify(original) == "birth_date_mismatch", "P1 independent birth date mismatch blocks verification");
        original.BirthDate = P1Identity.BirthDate;
        original.Status = P1Identity.Verify(original);
        check(P1Identity.MayAdvance(original, true, false) && !P1Identity.MayAdvance(original, false, false) &&
            !P1Identity.MayAdvance(original, true, true) && !P1Identity.MayAdvance(report.Transferred, true, false),
            "P1 stage advancement requires verified identity, current context and clean leases");
        report.Transferred.Status = "identity_verified";
        report.Constructed.Status = "publication_unverified";
        check(P1Identity.ComparisonOutcome(report.Constructed) == "p1_fm_reference_verified_comparison_unverified" &&
            report.Original.Status == "identity_verified" && report.Transferred.Status == "identity_verified",
            "P1 constructor failure leaves successful FM observations independent");
        report.Constructed.Status = "uid_mismatch";
        check(P1Identity.ComparisonOutcome(report.Constructed) == "p1_constructed_identity_mismatch",
            "P1 constructor wrong identity distinct from unresolved publication");
        string json = JsonSerializer.Serialize(report);
        check(json.Contains("screen_assisted") && json.Contains("team.Players") &&
            json.Contains("\"Original\"") && json.Contains("\"Transferred\"") && json.Contains("\"Constructed\""),
            "P1 JSON separates context and all three observations");
    }

    private static void ScalarControlsOffline(Action<bool, string> check)
    {
        var boundary = ScalarNumber.Signed(9007199254740993L);
        var unsigned = ScalarNumber.Unsigned(9223372036854775809UL);
        check(boundary.ExactValue == "9007199254740993" && !boundary.TryExactReal(out _),
            "signed exact representation beyond binary64 precision");
        check(unsigned.ExactValue == "9223372036854775809" && !unsigned.TryExactReal(out _),
            "unsigned exact representation above Int64");
        check(!ScalarNumber.Unsigned(ulong.MaxValue).TryExactReal(out _) &&
            !ScalarNumber.Signed(long.MaxValue).TryExactReal(out _) &&
            ScalarNumber.Signed(long.MinValue).TryExactReal(out _), "binary64 integer overflow edges checked");
        check(!ScalarNumber.Signed(-31).Matches(ScalarNumber.Unsigned(31)) &&
            !ScalarNumber.Signed(0).Matches(ScalarNumber.Unsigned(0)), "sign and kind preserved including zero");
        check(ScalarNumber.Floating(double.NaN) == null && ScalarNumber.Floating(double.NegativeInfinity) == null,
            "nonfinite values rejected");
        check(!ScalarNumber.Floating(-0d).Matches(ScalarNumber.Floating(0d)), "raw signed floating zero preserved");
        check(ScalarNumber.Unsigned(uint.MaxValue).TryUid(out uint uid) && uid == uint.MaxValue &&
            !ScalarNumber.SupportsInt32Constructor(uid) && ScalarNumber.SupportsInt32Constructor(int.MaxValue),
            "UID representation exceeds Int32 constructor range");
        check(!ScalarNumber.Signed(0).TryUid(out _) && !ScalarNumber.Signed(-1).TryUid(out _) &&
            !ScalarNumber.Unsigned((ulong)uint.MaxValue + 1).TryUid(out _) &&
            !ScalarNumber.Floating(731).TryUid(out _), "UID zero negative oversized and floating rejected");
        var expected = ScalarNumber.Signed(731);
        var observed = new ScalarRead { Status = "decoded", Number = ScalarNumber.Signed(0) };
        check(observed.Compare(expected) == "value_mismatch" && observed.Compare(ScalarNumber.Unsigned(0)) == "number_kind_mismatch" &&
            observed.Compare(ScalarNumber.Signed(0)) == "value_match", "decoded mismatch kind mismatch and actual zero separated");
        string[] failures = { "managed_null", "typed_null", "number_invalid", "unsupported_type", "conversion_failed", "non_finite" };
        check(failures.All(status => new ScalarRead { Status = status }.Compare(expected) == status),
            "failed decoding never becomes raw value mismatch");
        check(unsigned.CompareDisplay("9223372036854775809") == "display_match" &&
            boundary.CompareDisplay("9007199254740992") == "display_mismatch" &&
            expected.CompareDisplay("731.0") == "display_unparsed" &&
            expected.CompareDisplay(null) == "display_missing", "display comparison independent and invariant");
        string json = JsonSerializer.Serialize(unsigned);
        check(json.Contains("\"9223372036854775809\"") && !json.Contains("\"Value\""),
            "diagnostic JSON carries lossless text without boxing payload");
        check(P0Policy.Allows("P0") && new[] { "A", "B", "P1", "P2", null }.All(track => !P0Policy.Allows(track)) &&
            P0Policy.Missing("typed_null") && P0Policy.Missing("managed_null") && P0Policy.Missing("invalid_key") &&
            !P0Policy.Missing("decoded"), "P0-only gate and missing-path control");
        var report = new DiagnosticReport();
        check(report.Schema == "potentialproject.g1.diagnostic/4" &&
            !EvaluationInputBoundary.Allows(report.Schema, report.Usage, report.SourceStatus), "v4 diagnostics cannot enter evaluation");
    }

    internal static void Run(Action<bool, string> check)
    {
        ScalarControlsOffline(check);
        P1Offline(check);
        MatchIdentityOffline(check);
        ReferenceExperiments(check);
        var world = new WorldSession();
        world.Observe(true, 1, 2, 10);
        world.Observe(true, 1, 2, 10);
        check(!world.Ready, "same frame does not establish world readiness");
        world.Observe(true, 1, 2, 11);
        var evidence = new SaveEvidence();
        long firstGeneration = world.Generation;
        check(evidence.Grade(world) == "E1" && !evidence.AllowsIntegration(world, firstGeneration),
            "ready but unverified source blocks G1-C");
        evidence.Candidate();
        check(evidence.Grade(world) == "E2" && !evidence.AllowsIntegration(world, firstGeneration),
            "selection or loading candidate cannot prove success");
        check(evidence.Request(1, world) && !evidence.Complete(1, false, true, world),
            "failed load never confirms source");
        evidence.Request(2, world);
        evidence.Request(3, world);
        check(!evidence.Complete(2, true, true, world) && evidence.Pending,
            "old completion cannot complete a newer request");
        evidence.Invalidate();
        check(!evidence.Complete(3, true, true, world), "cancelled request rejects late completion");
        evidence.Request(4, world);
        check(!evidence.Complete(4, true, false, world), "different file cannot confirm source");
        evidence.Request(5, world);
        world.Observe(true, 1, 2, 12);
        world.Observe(true, 1, 2, 13);
        firstGeneration = world.Generation;
        check(evidence.Complete(5, true, true, world) && evidence.AllowsIntegration(world, firstGeneration),
            "mock correlated source applies only to its ready generation");
        world.Invalidate();
        world.Observe(true, 1, 2, 14);
        world.Observe(true, 1, 2, 15);
        check(world.Generation != firstGeneration && !evidence.AllowsIntegration(world, world.Generation),
            "same-object reentry after observed reload invalidates prior confirmation");

        int subscribed = 0, unsubscribed = 0;
        var subscription = new Subscription(() => subscribed++, () => unsubscribed++);
        subscription.Dispose();
        subscription.Dispose();
        check(subscribed == 1 && unsubscribed == 1, "event subscription released exactly once");
        bool attachFailed = false;
        try { new Subscription(() => throw new InvalidOperationException(), () => unsubscribed++); }
        catch (InvalidOperationException) { attachFailed = true; }
        check(attachFailed && unsubscribed == 2, "failed attach attempts targeted subscription cleanup");
        var oldCallback = new BindingNotification();
        oldCallback.Signal();
        check(oldCallback.Take() && !oldCallback.Take(), "initial callback can be consumed");
        oldCallback.Close();
        oldCallback.Signal();
        check(!oldCallback.Take(), "late callback cannot reopen a closed binding");

        check(FieldRead.FromValue(FieldKind.Id, true).Status == "invalid_value" &&
            FieldRead.FromValue(FieldKind.Id, 1d).Status == "invalid_value", "wrong UID type rejected");
        check(FieldRead.FromValue(FieldKind.Count, 0L).Status == "actual_zero" &&
            FieldRead.FromValue(FieldKind.Count, null).Status == "pending", "actual zero distinct from missing data");

        var wrong = new FakeBindings { Uid = KnownUid + 1L };
        using (var probe = new PlayerProbe(wrong, ReadMode.Immediate, KnownUid, "test", () => true))
        {
            Drain(probe);
            check(probe.Result.Status == "uid_mismatch" && probe.StopBatch && wrong.OpenLists == 0,
                "mismatched runtime UID stops before list bindings");
        }

        var delayed = new FakeBindings { DelayUid = 2 };
        using (var probe = new PlayerProbe(delayed, ReadMode.Immediate, KnownUid, "test", () => true))
        {
            Drain(probe);
            check(probe.Result.StageStatuses["uid"] == "not_ready_immediate" &&
                delayed.OpenFields == delayed.ClosedFields, "immediate miss releases binding");
        }
        delayed = new FakeBindings { DelayUid = 2 };
        using (var probe = new PlayerProbe(delayed, ReadMode.Wait, KnownUid, "test", () => true))
        {
            Drain(probe);
            check(probe.Result.ReturnedUid == KnownUid && probe.WaitFrames == 8 &&
                probe.Result.Rows.Count == 1, "bounded wait reaches delayed UID and copies list data");
            var fields = probe.Result.Rows[0].Fields;
            check(fields["appearances"].Status == "actual_zero" &&
                fields["minutes_candidate"].Status == "timeout" &&
                fields["xgp_candidate"].Status == "unverified_mapping",
                "stage output distinguishes zero, timeout and candidate mapping");
            check(delayed.OpenFields == delayed.ClosedFields && delayed.OpenLists == delayed.ClosedLists &&
                delayed.ClosedOwner == 1, "completed probe releases fields, lists and owner");
        }

        var changed = new FakeBindings();
        using (var probe = new PlayerProbe(changed, ReadMode.Immediate, KnownUid, "test", () => true))
        {
            while (probe.Result.Rows.Count == 0 && !probe.Finished) probe.Tick();
            changed.ReplaceRow = true;
            Drain(probe);
            check(probe.Result.Status == "collection_changed" && probe.Result.Rows.Count == 0 &&
                changed.OpenLists == changed.ClosedLists, "same-length row replacement invalidates copied list");
        }

        var interrupted = new FakeBindings { DelayUid = 2 };
        long startGeneration = world.Generation;
        using (var probe = new PlayerProbe(interrupted, ReadMode.Wait, KnownUid, "test",
            () => world.Continues(startGeneration)))
        {
            probe.Tick();
            world.Invalidate();
            Drain(probe);
            check(probe.Result.Status == "context_invalidated" && probe.StopBatch &&
                interrupted.OpenFields == interrupted.ClosedFields, "world transition cancels pending field");
        }

        var changedDuringRead = new FakeBindings();
        int continuityChecks = 0;
        using (var probe = new PlayerProbe(changedDuringRead, ReadMode.Immediate, KnownUid, "test",
            () => ++continuityChecks == 1))
        {
            probe.Tick();
            check(probe.Result.Status == "context_invalidated" && probe.StopBatch &&
                changedDuringRead.OpenFields == changedDuringRead.ClosedFields,
                "post-read continuity check invalidates a completed field");
        }

        double elapsed = 0;
        var timed = new FakeBindings();
        using (var probe = new PlayerProbe(timed, ReadMode.Immediate, KnownUid, "test", () => true, () => elapsed))
        {
            while (probe.Result.Rows.Count == 0 && !probe.Finished) probe.Tick();
            elapsed = 15000;
            Drain(probe);
            check(probe.Result.Status == "timeout" && probe.Result.Rows.Single().Status == "partial" &&
                timed.OpenFields == timed.ClosedFields && timed.OpenLists == timed.ClosedLists,
                "total timeout retains marked partial data and releases bindings");
        }

        var report = new DiagnosticReport();
        using (var parsed = JsonDocument.Parse(JsonSerializer.Serialize(report)))
        {
            var root = parsed.RootElement;
            check(root.GetProperty("Usage").GetString() == "diagnostic_only" &&
                root.GetProperty("SourceStatus").GetString() == "source_unverified", "diagnostic schema retains explicit restriction");
        }
        check(!EvaluationInputBoundary.Allows(report.Schema, report.Usage, report.SourceStatus) &&
            !EvaluationInputBoundary.Allows(report.Schema, "evaluation_input", "source_verified") &&
            !EvaluationInputBoundary.Allows("potentialproject.evaluation/1", "evaluation_input", null),
            "future input contract rejects diagnostics, relabeling and absent source evidence");
    }

    private static void ReferenceExperiments(Action<bool, string> check)
    {
        check(BindingControl.Classify(false, false, false) == "invalid_key" &&
            BindingControl.Classify(true, false, false) == "managed_null" &&
            BindingControl.Classify(true, true, true) == "typed_null" &&
            BindingControl.Classify(true, true, false) == "value_present", "binding key and null forms remain distinct");
        check(BindingControl.SetOutcome(false, false) == "set_key_invalid" &&
            BindingControl.SetOutcome(true, false) == "readback_mismatch", "Set failure distinguished from readback mismatch");
        check(BindingControl.Passes("readback_match", true, "typed_null") &&
            !BindingControl.Passes("readback_mismatch", true, "typed_null") &&
            !BindingControl.Passes("readback_match", true, "value_present"), "experiment 0 requires both controls");
        var trace = new BindingTrace();
        trace.MarkFrame(5);
        var callback = new BindingCallbackTrace(trace, "person.UniqueId");
        callback.Signal(true);
        callback.Publish();
        callback.Signal(false);
        callback.Close();
        trace.MarkFrame(6);
        callback.Signal(true);
        check(trace.Snapshot().Select(e => e.Operation).SequenceEqual(new[] { "callback_during_bind", "callback", "late_callback" }) &&
            trace.Snapshot().Last().Frame == 6, "callback trace preserves synchronous, published and late delivery");
        trace.Add("list", "cleanup_failed", "fixture");
        check(trace.CleanupFailed, "cleanup failure is surfaced in binding evidence");
        var rows = new[] { new object(), new object() };
        var snapshot = new RosterSnapshot<object>(rows.Length, i => rows[i], ReferenceEquals);
        rows[1] = new object();
        check(snapshot.Matches(0, rows.Length, i => rows[i]) &&
            !snapshot.MatchesAll(rows.Length, i => rows[i]), "same-length replacement detected behind selected element");
        bool current = true;
        var scoped = new ScopedReference<object>(new object(), () => current);
        check(scoped.IsCurrent(), "reference is usable within its original context");
        current = false;
        bool refused = false;
        try { _ = scoped.Value; }
        catch (InvalidOperationException) { refused = true; }
        scoped.Dispose();
        current = true;
        check(refused && !scoped.IsCurrent(), "world or context change and disposal invalidate the reference");
        check(!ReferenceExperimentGate.MayReadStats(false, true, true, false) &&
            !ReferenceExperimentGate.MayReadStats(true, false, true, false) &&
            !ReferenceExperimentGate.MayReadStats(true, true, false, false) &&
            !ReferenceExperimentGate.MayReadStats(true, true, true, true) &&
            ReferenceExperimentGate.MayReadStats(true, true, true, false), "stats require controls and current FM identity, not direct UID success");

        var expected = new ExpectedPlayerIdentity { Uid = KnownUid, ClubId = 14, BirthDate = "2000-05-01" };
        check(ReferenceExperimentGate.VerifyIdentity(expected, new PlayerResult { ReturnedUid = KnownUid }) == "identity_evidence_unavailable" &&
            ReferenceExperimentGate.VerifyIdentity(expected, new PlayerResult { ReturnedUid = KnownUid, ClubId = 15,
                DateOfBirth = expected.BirthDate }) == "identity_mismatch", "matching UID does not replace independent evidence");
        var input = new FakeBindings();
        using (var probe = new PlayerProbe(input, ReadMode.Immediate, KnownUid, "fixture", () => true,
            expected: expected, identityOnly: true))
        {
            Drain(probe);
            check(probe.Result.Status == "identity_verified" && input.OpenLists == 0,
                "experiment 1 verifies identity without touching statistics");
        }

        var selection = new StatsSelection { CompetitionId = 14, ClubId = 14, StageId = 14,
            SeasonYear = 2027, Appearances = 34, Goals = 7, Assists = 12 };
        input = new FakeBindings { Values = path =>
            path == "stats.SeasonYear" ? 2027L : path == "stats.Appearances" ? 34L :
            path == "stats.Goals" ? 7L : path == "stats.Assists" ? 12L :
            path == "stats.MinutesPlayed" ? 2550L : (object)null };
        using (var probe = new PlayerProbe(input, ReadMode.Immediate, KnownUid, "fixture", () => true,
            expected: expected, selection: selection))
        {
            Drain(probe);
            var row = probe.Result.Rows.Single();
            check(probe.Result.Status == "candidate_metrics_read" && input.OpenLists == 1 &&
                row.Fields["minutes_candidate"].Status == "unverified_mapping",
                "experiment 3 reads one matching competition without promoting candidate minutes");
        }
        input = new FakeBindings { Values = path => path == "stats.SeasonYear" ? 2026L : (object)null };
        using (var probe = new PlayerProbe(input, ReadMode.Immediate, KnownUid, "fixture", () => true,
            expected: expected, selection: selection))
        {
            Drain(probe);
            check(probe.Result.Status == "scope_unverified" &&
                !probe.Result.Rows.Single().Fields.ContainsKey("appearances"),
                "scope mismatch blocks basic and advanced reads");
        }
        input = new FakeBindings { Values = path => path == "stats.SeasonYear" ? 2027L : (object)null };
        using (var probe = new PlayerProbe(input, ReadMode.Immediate, KnownUid, "fixture", () => true,
            expected: expected, selection: selection))
        {
            Drain(probe);
            check(probe.Result.Status == "basic_reference_not_matched" &&
                !probe.Result.Rows.Single().Fields.ContainsKey("minutes_candidate"),
                "basic comparison failure blocks minutes and advanced reads");
        }

        using (var probe = new PlayerProbe(new FakeBindings { FailCleanup = true }, ReadMode.Immediate,
            KnownUid, "fixture", () => true, expected: expected, identityOnly: true))
        {
            Drain(probe);
            check(probe.StopBatch && probe.Result.Reason.StartsWith("cleanup_failed:", StringComparison.Ordinal),
                "reference owner cleanup failure blocks later experiments");
        }
    }

    private static void Drain(PlayerProbe probe)
    {
        for (int i = 0; i < 256 && !probe.Finished; i++) probe.Tick();
        if (!probe.Finished) throw new InvalidOperationException("probe did not finish");
    }

    private sealed class FakeBindings : IPlayerBindings
    {
        public long Uid = KnownUid;
        public int DelayUid;
        public bool ReplaceRow;
        public bool FailCleanup;
        public Func<string, object> Values;
        public int OpenFields, ClosedFields, OpenLists, ClosedLists, ClosedOwner;

        public IFieldLease Bind(string path, FieldKind kind)
        {
            OpenFields++;
            int reads = 0;
            return new Field(() =>
            {
                object value = path == "person.UniqueId" ? (++reads > DelayUid ? (object)Uid : null) :
                    kind == FieldKind.Id ? (object)14L :
                    kind == FieldKind.Date ? "2000-05-01" :
                    path.Contains("MinutesPlayed") ? null :
                    kind == FieldKind.Count ? (object)0L : (object)1.5d;
                return FieldRead.FromValue(kind, Values?.Invoke(path) ?? value);
            }, () => ClosedFields++);
        }

        public IListLease BindList(string path)
        {
            OpenLists++;
            return new List(this, path == "person.SeasonStatsList" ? 1 : 0);
        }

        public void Dispose()
        {
            ClosedOwner++;
            if (FailCleanup) throw new InvalidOperationException("fixture");
        }

        private sealed class Field : IFieldLease
        {
            private readonly Func<FieldRead> read;
            private readonly Action close;
            public Field(Func<FieldRead> read, Action close) { this.read = read; this.close = close; }
            public FieldRead Read() => read();
            public void Dispose() => close();
        }

        private sealed class List : IListLease
        {
            private readonly FakeBindings owner;
            private readonly int count;
            public List(FakeBindings owner, int count) { this.owner = owner; this.count = count; }
            public int Count() => count;
            public bool ContainsSameList() => true;
            public bool Select(int index) => index < count;
            public bool SameRow(int index) => !owner.ReplaceRow;
            public void Dispose() => owner.ClosedLists++;
        }
    }
}
