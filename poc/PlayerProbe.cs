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
        private const int MaxRows = 128;
        private const int MaxWaitFrames = 6;

        public PlayerResult Result { get; }
        public bool Finished { get; private set; }
        public bool StopBatch { get; private set; }
        public int Calls { get; private set; }
        public double MaxStepMs { get; private set; }
        public double MaxFieldReadMs { get; private set; }
        public int WaitFrames { get; private set; }

        public PlayerProbe(IPlayerBindings bindings, ReadMode mode, int uid, string target,
            Func<bool> continuous, Func<double> elapsed = null)
        {
            this.bindings = bindings;
            this.mode = mode;
            this.continuous = continuous;
            this.elapsed = elapsed ?? (() => timer.Elapsed.TotalMilliseconds);
            Result = new PlayerResult { Target = target, RequestedUid = uid, Status = "partial" };
            steps = Collect(uid).GetEnumerator();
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

        private IEnumerable<int> Read(string path, FieldKind kind, Action<FieldRead> save)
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

        private IEnumerable<int> Collect(int uid)
        {
            FieldRead id = null;
            foreach (int step in Read("person.UniqueId", FieldKind.Id, v => id = v)) yield return step;
            Result.StageStatuses["uid"] = id.Status;
            if (!(id.Value is long returned) || returned != uid)
            {
                Result.ReturnedUid = id.Value is long wrong ? (int?)wrong : null;
                Result.Status = id.Value == null ? "uid_unresolved" : "uid_mismatch";
                StopBatch = id.Value != null;
                yield break;
            }
            Result.ReturnedUid = (int)returned;
            Result.StageStatuses["uid"] = "uid_resolved";
            foreach (int step in Read("person.Team.UniqueId", FieldKind.Id, v =>
            {
                Result.TeamId = v.Value is long value ? (double?)value : null;
                Result.StageStatuses["team"] = v.Status;
            })) yield return step;
            foreach (int step in Read("person.Team.Club.UniqueId", FieldKind.Id, v =>
            {
                Result.ClubId = v.Value is long value ? (double?)value : null;
                Result.StageStatuses["club"] = v.Status;
            })) yield return step;
            foreach (int step in Read("person.DateOfBirth", FieldKind.Date, v =>
            {
                Result.DateOfBirth = v.Value as string;
                Result.StageStatuses["date_of_birth"] = v.Status;
            })) yield return step;

            foreach (int step in ReadList("SeasonStatsList", "competition_candidate", "", false)) yield return step;
            if (!StopBatch)
                foreach (int step in ReadList("CareerStatsPerSeason", "career_season_team", "SeasonStats.", true)) yield return step;
            if (!StopBatch)
                foreach (int step in ReadList("CareerStatsPerSeasonLeagueOnly", "career_league_category", "SeasonStatLeagueOnly.", true)) yield return step;
            Result.Status = StopBatch ? "collection_changed" : "diagnostic_complete";
        }

        private IEnumerable<int> ReadList(string name, string scope, string prefix, bool history)
        {
            using (var list = bindings.BindList("person." + name))
            {
                int count;
                var started = elapsed();
                for (int frame = 0; ; frame++)
                {
                    Calls++;
                    count = list.Count();
                    if (count != -1 || mode == ReadMode.Immediate || frame >= MaxWaitFrames || elapsed() - started >= 250) break;
                    WaitFrames++;
                    yield return 0;
                }
                string status = count == -2 ? "invalid_type" : count == -1 ?
                    (mode == ReadMode.Immediate ? "not_ready_immediate" : "timeout") :
                    count == 0 ? "row_missing" : count > MaxRows ? "row_limit" : "list_ready";
                Result.StageStatuses[name] = status;
                if (status != "list_ready") yield break;
                int firstRow = Result.Rows.Count;
                for (int index = 0; index < count; index++)
                {
                    Calls++;
                    if (!list.ContainsSameList())
                    {
                        InvalidateList(name, firstRow);
                        yield break;
                    }
                    var row = new StatsRow { Source = "person." + name, Index = index, Scope = scope, Status = "partial" };
                    Result.Rows.Add(row);
                    if (!list.Select(index))
                    {
                        row.Status = "row_missing";
                        yield return 0;
                        continue;
                    }
                    using (var fields = ReadRow(row, prefix, history).GetEnumerator())
                    {
                        while (true)
                        {
                            Calls++;
                            if (!list.ContainsSameList() || !list.SameRow(index))
                            {
                                InvalidateList(name, firstRow);
                                yield break;
                            }
                            if (!fields.MoveNext()) break;
                            yield return fields.Current;
                        }
                    }
                    row.Status = "observed_row";
                }
                for (int index = 0; index < count; index++)
                {
                    Calls++;
                    if (!list.ContainsSameList() || !list.SameRow(index))
                    {
                        InvalidateList(name, firstRow);
                        yield break;
                    }
                    yield return 0;
                }
            }
        }

        private void InvalidateList(string name, int start)
        {
            Result.Rows.RemoveRange(start, Result.Rows.Count - start);
            Result.StageStatuses[name] = "collection_changed";
            StopBatch = true;
        }

        private IEnumerable<int> ReadRow(StatsRow row, string prefix, bool history)
        {
            foreach (int step in Add(row, history ? "club_id" : "competition_unique_id",
                history ? "Team.Club.UniqueId" : "Competition.UniqueId", FieldKind.Id, "scope", true)) yield return step;
            foreach (int step in Add(row, "season_year", "SeasonYear", FieldKind.Count, "scope", true)) yield return step;
            if (!history)
                foreach (int step in Add(row, "stage_id", "Stage.UniqueId", FieldKind.Id, "scope", true)) yield return step;
            foreach (int step in Add(row, "appearances", "Appearances", FieldKind.Count, "basic", false)) yield return step;
            foreach (int step in Add(row, "goals", "Goals", FieldKind.Count, "basic", false)) yield return step;
            foreach (int step in Add(row, "assists", prefix + "Assists", FieldKind.Count, "basic", false)) yield return step;
            foreach (int step in Add(row, "rating", prefix + "AverageRating", FieldKind.Real, "basic", true)) yield return step;
            if (!history)
            {
                foreach (int step in Add(row, "clean_sheets", "CleanSheets", FieldKind.Count, "basic", false)) yield return step;
                foreach (int step in Add(row, "goals_conceded_candidate", "GoalsConceded", FieldKind.Count, "basic", true)) yield return step;
            }
            foreach (int step in Add(row, "minutes_candidate", prefix + "MinutesPlayed", FieldKind.Count, "minutes", true)) yield return step;
            foreach (int step in Add(row, "xa_candidate", prefix + "ExpectedAssists", FieldKind.Real, "advanced", true)) yield return step;
            foreach (int step in Add(row, "xg_candidate", prefix + "ExpectedGoals", FieldKind.Real, "advanced", true)) yield return step;
            foreach (int step in Add(row, "xgp_candidate", prefix + "ExpectedGoalsPrevented", FieldKind.SignedReal, "advanced", true)) yield return step;
        }

        private IEnumerable<int> Add(StatsRow row, string name, string path, FieldKind kind, string stage, bool candidate)
        {
            return Read("stats." + path, kind, value =>
            {
                var sample = new Sample
                {
                    Source = path,
                    Unit = stage == "minutes" ? "minutes_candidate" : kind.ToString(),
                    Stage = stage,
                    Status = candidate && value.Value != null ? "unverified_mapping" : value.Status,
                    Value = value.Value is long count ? (double?)count : value.Value as double?
                };
                row.Fields.Add(name, sample);
            });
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
