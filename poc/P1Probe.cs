using System;
using System.Collections.Generic;
using System.Diagnostics;
using Il2CppInterop.Runtime;
using SI.Bindable;
using SI.Core;

namespace PotentialProject.G1
{
    internal sealed class P1Probe
    {
        private readonly Bindings bindings;
        private readonly BindingTrace trace;
        private readonly Func<bool> continuous;
        private readonly P1Result result;
        private FmRosterReferenceSource roster;

        public string Outcome { get; private set; } = "p1_incomplete";

        public P1Probe(Bindings bindings, BindingTrace trace, Func<bool> continuous, P1Result result)
        {
            this.bindings = bindings;
            this.trace = trace;
            this.continuous = continuous;
            this.result = result;
        }

        public IEnumerable<int> Run()
        {
            using (roster = new FmRosterReferenceSource(bindings, P1Identity.RosterPath, "screen_assisted", trace, continuous))
            {
                var prepare = Stopwatch.StartNew();
                int count;
                for (int waited = 0;; waited++)
                {
                    count = roster.Count();
                    result.RosterStatus = roster.LastState;
                    if (prepare.ElapsedMilliseconds >= P1Identity.WaitMs) { Outcome = "roster_timeout"; yield break; }
                    if (count != -1 || !P1Identity.MayWait(waited, prepare.ElapsedMilliseconds)) break;
                    yield return 0;
                }
                result.RosterCount = count >= 0 ? (int?)count : null;
                if (!continuous()) { Outcome = "context_invalidated"; yield break; }
                if (count <= 0 || count > FmRosterReferenceSource.MaxRows)
                {
                    Outcome = count == -1 ? "roster_not_ready" : count == -2 ? "roster_invalid" :
                        count == 0 ? "roster_empty" : "roster_limit";
                    yield break;
                }
                for (int i = 0; i < count; i++)
                {
                    if (!roster.Validate()) { Outcome = "roster_changed"; yield break; }
                    using (var reference = roster.At(i))
                    {
                        if (reference != null)
                        {
                            foreach (int step in CompareRow(i, reference)) yield return step;
                            if (Outcome != "p1_incomplete") yield break;
                        }
                    }
                    yield return 0;
                }
                Outcome = "target_not_identified";
            }
        }

        private IEnumerable<int> CompareRow(int index, PlayerReferenceLease reference)
        {
            var original = new P1Stage { Path = P1Identity.RosterPath + "." +
                index.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            bool Current() => continuous() && reference.IsCurrent() && roster.Validate();
            var timer = Stopwatch.StartNew();
            using (var row = roster.BindOriginalRow(index))
            {
                TypedValue currentRow = null;
                foreach (int step in Poll(row, original, Current, value => currentRow = value)) yield return step;
                if (currentRow == null || !roster.MatchesOriginalRow(index, currentRow))
                {
                    if (original.Status != "context_invalidated" && original.Status != "timeout")
                        original.Status = currentRow == null ? row.LastState : "row_binding_mismatch";
                    CountScan(original.Status);
                    if (!P1Identity.Pending(original.Status) && original.Status != "timeout")
                    {
                        Copy(original, result.Original, timer);
                        Outcome = "original_row_unverified";
                    }
                    yield break;
                }

                InspectReference(original, currentRow);
                bool OriginalCurrent() => Current() && roster.MatchesOriginalRow(index, row.GetRaw(record: false));
                foreach (int step in ReadIdentity(original, field => roster.BindOriginalField(row, field), OriginalCurrent))
                    yield return step;
                CountScan(original.Status);
                if (original.Status == "uid_mismatch") yield break; // Other roster entries are expected.
                if (original.ReturnedUid == null && (P1Identity.Pending(original.Status) || original.Status == "timeout"))
                    yield break;
                Copy(original, result.Original, timer);
                if (!P1Identity.MayAdvance(original, OriginalCurrent(), trace.CleanupFailed))
                {
                    Outcome = "original_identity_unverified";
                    yield break;
                }
                yield return 0;
                if (!OriginalCurrent()) { Outcome = "context_invalidated"; yield break; }

                foreach (int step in ReadPublished(result.Transferred, currentRow, OriginalCurrent)) yield return step;
                if (!OriginalCurrent()) { Outcome = "context_invalidated"; yield break; }
                if (!P1Identity.MayAdvance(result.Transferred, OriginalCurrent(), trace.CleanupFailed))
                {
                    Outcome = "transfer_identity_unverified";
                    yield break;
                }

                yield return 0;
                if (!OriginalCurrent()) { Outcome = "context_invalidated"; yield break; }
                using (var source = new UidConstructedReferenceSource(P1Identity.Uid, "screen_assisted", OriginalCurrent))
                using (var constructed = source.At(0))
                {
                    foreach (int step in ReadPublished(result.Constructed, constructed.Value,
                        () => OriginalCurrent() && constructed.IsCurrent())) yield return step;
                }
                Outcome = !OriginalCurrent() ? "context_invalidated" :
                    P1Identity.ComparisonOutcome(result.Constructed);
            }
        }

        private IEnumerable<int> ReadPublished(P1Stage stage, TypedValue input, Func<bool> current)
        {
            var timer = Stopwatch.StartNew();
            stage.Path = "person";
            stage.Status = "publication_unverified";
            try
            {
                if (!current()) { stage.Status = "context_invalidated"; yield break; }
                using (var root = new ProbeBindings(bindings, trace))
                {
                    if (!root.TrySetReadback("person", input, out var readback))
                    {
                        stage.Publication = "set_key_invalid";
                        yield break;
                    }
                    InspectReference(stage, readback);
                    stage.Publication = SameValue(input, readback) ? "readback_match" :
                        BindingControl.Classify(true, readback != null, readback != null && readback.IsNull);
                    if (stage.Publication != "readback_match")
                    {
                        if (stage.Publication == "value_present") stage.Publication = "readback_mismatch";
                        yield break;
                    }
                    foreach (int step in ReadIdentity(stage, field => root.Bind("person." + field), current))
                        yield return step;
                }
            }
            finally
            {
                stage.ElapsedMs = timer.Elapsed.TotalMilliseconds;
                GC.KeepAlive(input);
            }
        }

        private static IEnumerable<int> ReadIdentity(P1Stage stage, Func<string, ProbeBindings.ValueLease> bind,
            Func<bool> current)
        {
            using (var uid = bind("UniqueId"))
            {
                foreach (int step in Poll(uid, stage, current, value => stage.UidRead = FmNumberDecoder.Read(value, true)))
                    yield return step;
                if (stage.Status == "context_invalidated" || stage.Status == "timeout") yield break;
                if (uid.LastState == "invalid_key") { stage.Status = "uid_key_invalid"; yield break; }
                stage.Status = P1Identity.UidStatus(stage);
                if (stage.Status != "uid_match") yield break;
            }
            if (!current()) { stage.Status = "context_invalidated"; yield break; }
            using (var date = bind("DateOfBirth"))
            {
                foreach (int step in Poll(date, stage, current, value =>
                {
                    if (value == null || value.IsNull) { stage.BirthDateStatus = date.LastState; return; }
                    stage.BirthDateDeclaredType = value.DataType?.FullName;
                    stage.BirthDateWrapperType = value.GetIl2CppType()?.FullName;
                    stage.BirthDatePayloadType = value.Get()?.GetIl2CppType()?.FullName;
                    stage.BirthDate = ProbeBindings.Date(value);
                    stage.BirthDateStatus = stage.BirthDate == null ? "invalid_date" : "decoded";
                })) yield return step;
                if (stage.Status == "context_invalidated" || stage.Status == "timeout")
                {
                    stage.BirthDateStatus = stage.Status;
                    yield break;
                }
                stage.Status = current() ? P1Identity.Verify(stage) : "context_invalidated";
            }
        }

        private static IEnumerable<int> Poll(ProbeBindings.ValueLease lease, P1Stage stage, Func<bool> current,
            Action<TypedValue> copy)
        {
            var timer = Stopwatch.StartNew();
            for (int waited = 0;; waited++)
            {
                if (!current()) { stage.Status = "context_invalidated"; yield break; }
                var value = lease.GetRaw();
                if (!P1Identity.Pending(lease.LastState))
                {
                    copy(value);
                    if (!current()) stage.Status = "context_invalidated";
                    else if (timer.ElapsedMilliseconds >= P1Identity.WaitMs) stage.Status = "timeout";
                    yield break;
                }
                if (!P1Identity.MayWait(waited, timer.ElapsedMilliseconds))
                {
                    stage.Status = "timeout";
                    yield break;
                }
                stage.WaitFrames++;
                yield return 0;
            }
        }

        private void CountScan(string status)
        {
            result.ScanStatuses.TryGetValue(status, out int count);
            result.ScanStatuses[status] = count + 1;
        }

        private static void InspectReference(P1Stage stage, TypedValue value)
        {
            stage.ReferenceDeclaredType = value?.DataType?.FullName;
            stage.ReferenceWrapperType = value?.GetIl2CppType()?.FullName;
            if (value != null && !value.IsNull) stage.ReferencePayloadType = value.Get()?.GetIl2CppType()?.FullName;
        }

        private static bool SameValue(TypedValue expected, TypedValue actual)
        {
            if (actual == null || actual.IsNull) return false;
            if (Il2CppSystem.Object.ReferenceEquals(expected, actual)) return true;
            var left = expected.Get();
            var right = actual.Get();
            return left != null && right != null && Il2CppSystem.Object.ReferenceEquals(left, right);
        }

        private static void Copy(P1Stage source, P1Stage destination, Stopwatch timer)
        {
            destination.Path = source.Path;
            destination.Status = source.Status;
            destination.ReferenceDeclaredType = source.ReferenceDeclaredType;
            destination.ReferenceWrapperType = source.ReferenceWrapperType;
            destination.ReferencePayloadType = source.ReferencePayloadType;
            destination.UidRead = source.UidRead;
            destination.ReturnedUid = source.ReturnedUid;
            destination.BirthDate = source.BirthDate;
            destination.BirthDateStatus = source.BirthDateStatus;
            destination.BirthDateDeclaredType = source.BirthDateDeclaredType;
            destination.BirthDateWrapperType = source.BirthDateWrapperType;
            destination.BirthDatePayloadType = source.BirthDatePayloadType;
            destination.WaitFrames = source.WaitFrames;
            destination.ElapsedMs = timer.Elapsed.TotalMilliseconds;
        }
    }
}
