using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PotentialProject.G1
{
    internal enum FieldKind { Id, Count, Real, SignedReal, Date }
    internal enum ReadMode { Immediate, Wait }

    internal sealed class FieldRead
    {
        public string Status { get; }
        public object Value { get; }

        public FieldRead(string status, object value = null)
        {
            Status = status;
            Value = value;
        }

        public static FieldRead FromValue(FieldKind kind, object value)
        {
            if (value == null) return new FieldRead("pending");
            switch (kind)
            {
                case FieldKind.Id:
                case FieldKind.Count:
                    if (!(value is long whole) || whole < (kind == FieldKind.Id ? 1 : 0) || whole > int.MaxValue)
                        return new FieldRead("invalid_value");
                    break;
                case FieldKind.Date:
                    if (!(value is string date) || Collector.CheckpointDate(date) == null)
                        return new FieldRead("invalid_value");
                    break;
                default:
                    if (!(value is double real) || double.IsInfinity(real) || double.IsNaN(real) ||
                        (kind != FieldKind.SignedReal && real < 0))
                        return new FieldRead("invalid_value");
                    break;
            }
            return new FieldRead(value.Equals(0L) || value.Equals(0d) ? "actual_zero" : "observed", value);
        }
    }

    internal interface IFieldLease : IDisposable
    {
        FieldRead Read();
    }

    internal interface IListLease : IDisposable
    {
        // -1 is pending and -2 is an unexpected type.
        int Count();
        bool ContainsSameList();
        bool Select(int index);
        bool SameRow(int index);
    }

    internal interface IPlayerBindings : IDisposable
    {
        IFieldLease Bind(string path, FieldKind kind);
        IListLease BindList(string path);
    }

    internal sealed class PlayerProbe : IDisposable
    {
        private readonly IPlayerBindings bindings;
        private readonly ReadMode mode;
        private readonly IEnumerator<int> steps;
        private readonly Stopwatch timer = Stopwatch.StartNew();
        private readonly Func<bool> continuous;
        private readonly Func<double> elapsed;
        private const int MaxWaitFrames = 6;

        public PlayerResult Result { get; }
        public bool Finished { get; private set; }
        public bool StopBatch { get; internal set; }
        public int Calls { get; internal set; }
        public double MaxStepMs { get; private set; }
        public double MaxFieldReadMs { get; private set; }
        public int WaitFrames { get; internal set; }

        public PlayerProbe(IPlayerBindings bindings, ReadMode mode, int uid, string target,
            Func<bool> continuous, Func<double> elapsed = null, ExpectedPlayerIdentity expected = null,
            bool identityOnly = false, StatsSelection selection = null)
        {
            this.bindings = bindings;
            this.mode = mode;
            this.continuous = continuous;
            this.elapsed = elapsed ?? (() => timer.Elapsed.TotalMilliseconds);
            Result = new PlayerResult { Target = target, RequestedUid = uid, Status = "partial" };
            steps = Collect(uid, expected, identityOnly, selection).GetEnumerator();
        }

        public void Tick()
        {
            if (Finished) return;
            var stepTimer = Stopwatch.StartNew();
            try
            {
                if (!continuous()) { Finish("context_invalidated", true); return; }
                if (elapsed() >= 15000) { Finish("timeout", true); return; }
                bool pending = steps.MoveNext();
                if (!continuous()) { Finish("context_invalidated", true); return; }
                if (!pending) Finish(Result.Status, StopBatch);
            }
            catch (Exception ex)
            {
                Result.Reason = ex.GetType().Name;
                Finish("query_failed", true);
            }
            finally
            {
                MaxStepMs = Math.Max(MaxStepMs, stepTimer.Elapsed.TotalMilliseconds);
            }
        }

        internal IEnumerable<int> Read(string path, FieldKind kind, Action<FieldRead> save)
        {
            using (var lease = bindings.Bind(path, kind))
            {
                var started = elapsed();
                for (int frame = 0; ; frame++)
                {
                    Calls++;
                    var readTimer = Stopwatch.StartNew();
                    FieldRead value;
                    try { value = lease.Read(); }
                    finally { MaxFieldReadMs = Math.Max(MaxFieldReadMs, readTimer.Elapsed.TotalMilliseconds); }
                    if (value.Status != "pending")
                    {
                        save(value);
                        break;
                    }
                    if (mode == ReadMode.Immediate)
                    {
                        save(new FieldRead("not_ready_immediate"));
                        break;
                    }
                    if (frame >= MaxWaitFrames || elapsed() - started >= 250)
                    {
                        save(new FieldRead("timeout"));
                        break;
                    }
                    WaitFrames++;
                    yield return 0;
                }
            }
            yield return 0;
        }

        internal IPlayerBindings Bindings => bindings;
        internal ReadMode Mode => mode;
        internal int WaitLimit => MaxWaitFrames;
        internal double Elapsed() => elapsed();

        private IEnumerable<int> Collect(int uid, ExpectedPlayerIdentity expected, bool identityOnly, StatsSelection selection)
        {
            foreach (int step in PlayerIdentityProbe.Read(this, uid)) yield return step;
            if (Result.Status != "identity_observed") yield break;
            if (expected != null)
            {
                Result.Status = ReferenceExperimentGate.VerifyIdentity(expected, Result);
                if (Result.Status != "identity_verified")
                {
                    StopBatch = Result.Status == "identity_mismatch";
                    yield break;
                }
            }

            if (identityOnly) yield break;
            var stats = new SeasonCareerStatsReader(this);
            if (selection != null)
            {
                foreach (int step in stats.ReadSelectedCompetition(selection)) yield return step;
                yield break;
            }

            foreach (int step in stats.ReadList("SeasonStatsList", "competition_candidate", "", false)) yield return step;
            if (!StopBatch)
                foreach (int step in stats.ReadList("CareerStatsPerSeason", "career_season_team", "SeasonStats.", true)) yield return step;
            if (!StopBatch)
                foreach (int step in stats.ReadList("CareerStatsPerSeasonLeagueOnly", "career_league_category", "SeasonStatLeagueOnly.", true)) yield return step;
            Result.Status = StopBatch ? "collection_changed" : "diagnostic_complete";
        }

        private void Finish(string status, bool stop)
        {
            if (Finished) return;
            Finished = true;
            StopBatch = stop;
            Result.Status = status;
            Result.ElapsedMs = elapsed();
            Result.BindingReads = Calls;
            Exception cleanup = null;
            try { steps.Dispose(); }
            catch (Exception ex) { cleanup = ex; }
            try { bindings.Dispose(); }
            catch (Exception ex) { if (cleanup == null) cleanup = ex; }
            if (cleanup != null)
            {
                Result.Reason = "cleanup_failed:" + cleanup.GetType().Name;
                StopBatch = true;
            }
        }

        public void Dispose() => Finish("cancelled", true);
    }
}
