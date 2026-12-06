using System;
using System.Linq;
using System.Text.Json;
using PotentialProject.G1;

internal static class DiagnosticTests
{
    private const int KnownUid = 2000386941;

    internal static void Run(Action<bool, string> check)
    {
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
                return FieldRead.FromValue(kind, value);
            }, () => ClosedFields++);
        }

        public IListLease BindList(string path)
        {
            OpenLists++;
            return new List(this, path == "person.SeasonStatsList" ? 1 : 0);
        }

        public void Dispose() => ClosedOwner++;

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
