using System;

namespace PotentialProject.G1
{
    internal sealed class ScopedReference<T> : IDisposable where T : class
    {
        private T value;
        private readonly Func<bool> current;
        public ScopedReference(T value, Func<bool> current)
        {
            this.value = value;
            this.current = current;
        }
        public bool IsCurrent() => value != null && current();
        public T Value => IsCurrent() ? value : throw new InvalidOperationException("reference_invalidated");
        public void Dispose() => value = null;
    }

    internal sealed class RosterSnapshot<T>
    {
        private readonly T[] items;
        private readonly Func<T, T, bool> same;
        public RosterSnapshot(int count, Func<int, T> read, Func<T, T, bool> same)
        {
            this.same = same;
            items = new T[count];
            for (int index = 0; index < count; index++) items[index] = read(index);
        }
        public T this[int index] => items[index];
        public bool Matches(int index, int count, Func<int, T> read) =>
            count == items.Length && index >= 0 && index < count && same(items[index], read(index));
        public bool MatchesAll(int count, Func<int, T> read)
        {
            if (count != items.Length) return false;
            for (int index = 0; index < items.Length; index++)
                if (!same(items[index], read(index))) return false;
            return true;
        }
    }

    public sealed class ExpectedPlayerIdentity
    {
        public int Uid { get; set; }
        public int? ClubId { get; set; }
        public string BirthDate { get; set; }

        internal bool HasIndependentEvidence => ClubId > 0 || Collector.CheckpointDate(BirthDate) == BirthDate && BirthDate != null;
    }

    public sealed class StatsSelection
    {
        public int CompetitionId { get; set; }
        public int SeasonYear { get; set; }
        public int StageId { get; set; }
        public int ClubId { get; set; }
        public int? Appearances { get; set; }
        public int? Goals { get; set; }
        public int? Assists { get; set; }

        internal bool IsValid => CompetitionId > 0 && StageId > 0 && ClubId > 0 && SeasonYear >= 1900 &&
            SeasonYear < 2200 && Appearances >= 0 && Goals >= 0 && Assists >= 0;
    }

    internal static class ReferenceExperimentGate
    {
        public static bool MayReadStats(bool control, bool rosterIdentity, bool rosterStillCurrent, bool fatalComparison) =>
            control && rosterIdentity && rosterStillCurrent && !fatalComparison;

        public static string VerifyIdentity(ExpectedPlayerIdentity expected, PlayerResult observed)
        {
            if (observed.ReturnedUid != expected.Uid) return "uid_mismatch";
            if (!expected.HasIndependentEvidence) return "identity_evidence_required";
            if (expected.ClubId.HasValue && !observed.ClubId.HasValue ||
                expected.BirthDate != null && observed.DateOfBirth == null)
                return "identity_evidence_unavailable";
            if (expected.ClubId.HasValue && observed.ClubId != expected.ClubId ||
                expected.BirthDate != null && observed.DateOfBirth != expected.BirthDate)
                return "identity_mismatch";
            return "identity_verified";
        }
    }
}
