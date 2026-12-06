using System.Collections.Generic;

namespace PotentialProject.G1
{
    internal sealed class SeasonCareerStatsReader
    {
        private readonly PlayerProbe probe;
        private const int MaxRows = 128;
        public SeasonCareerStatsReader(PlayerProbe probe) => this.probe = probe;
        private PlayerResult Result => probe.Result;
        private IPlayerBindings bindings => probe.Bindings;
        private ReadMode mode => probe.Mode;
        private int MaxWaitFrames => probe.WaitLimit;
        private double elapsed() => probe.Elapsed();
        public IEnumerable<int> ReadSelectedCompetition(StatsSelection selection)
        {
            const string name = "SeasonStatsList";
            using (var list = bindings.BindList("person." + name))
            {
                int count;
                double start = elapsed();
                for (int frame = 0; ; frame++)
                {
                    probe.Calls++;
                    count = list.Count();
                    if (count != -1 || mode == ReadMode.Immediate || frame >= MaxWaitFrames || elapsed() - start >= 250) break;
                    probe.WaitFrames++;
                    yield return 0;
                }
                Result.StageStatuses[name] = count == -2 ? "invalid_type" : count == -1 ?
                    (mode == ReadMode.Immediate ? "not_ready_immediate" : "timeout") :
                    count == 0 ? "row_missing" : count > MaxRows ? "row_limit" : "list_ready";
                if (Result.StageStatuses[name] != "list_ready")
                {
                    Result.Status = "season_list_unavailable";
                    yield break;
                }

                StatsRow selected = null;
                bool unknownRow = false;
                const string scope = "scope";
                for (int index = 0; index < count; index++)
                {
                    if (!list.ContainsSameList()) { Changed(name); yield break; }
                    if (!list.Select(index)) { unknownRow = true; yield return 0; continue; }
                    var row = new StatsRow { Source = "person." + name, Scope = "competition_candidate", Index = index, Status = "partial" };
                    foreach (int step in Guard(list, index, Add(row, "competition_unique_id", "Competition.UniqueId",
                        FieldKind.Id, scope, true))) yield return step;
                    if (probe.StopBatch) yield break;
                    if (row.Fields["competition_unique_id"].Value == null) unknownRow = true;
                    if (!Matches(row, "competition_unique_id", selection.CompetitionId)) continue;
                    if (selected != null) { Result.Status = "competition_ambiguous"; yield break; }
                    selected = row;
                }

                for (int index = 0; index < count; index++)
                {
                    if (!list.ContainsSameList() || !list.SameRow(index)) { Changed(name); yield break; }
                    yield return 0;
                }
                if (unknownRow) { Result.Status = "competition_scope_ambiguous"; yield break; }
                if (selected == null) { Result.Status = "competition_not_observed"; yield break; }
                if (!list.ContainsSameList() || !list.SameRow(selected.Index) || !list.Select(selected.Index))
                { Changed(name); yield break; }
                Result.Rows.Add(selected);
                foreach (int step in Guard(list, selected.Index, ScopeAndMetrics(selected, selection))) yield return step;
            }
        }

        private IEnumerable<int> ScopeAndMetrics(StatsRow row, StatsSelection selection)
        {
            foreach (int step in Add(row, "club_id", "Team.Club.UniqueId", FieldKind.Id, "scope", true)) yield return step;
            foreach (int step in Add(row, "season_year", "SeasonYear", FieldKind.Count, "scope", true)) yield return step;
            foreach (int step in Add(row, "stage_id", "Stage.UniqueId", FieldKind.Id, "scope", true)) yield return step;
            if (!Matches(row, "club_id", selection.ClubId) || !Matches(row, "season_year", selection.SeasonYear) ||
                !Matches(row, "stage_id", selection.StageId))
            {
                Result.Status = "scope_unverified";
                yield break;
            }
            row.SeasonIdentityStatus = "candidate_matches_expected_scope";
            foreach (int step in Add(row, "appearances", "Appearances", FieldKind.Count, "basic", false)) yield return step;
            foreach (int step in Add(row, "goals", "Goals", FieldKind.Count, "basic", false)) yield return step;
            foreach (int step in Add(row, "assists", "Assists", FieldKind.Count, "basic", false)) yield return step;
            if (Result.RequestedUid == 2000407543)
            {
                foreach (int step in Add(row, "clean_sheets", "CleanSheets", FieldKind.Count, "basic", false)) yield return step;
                foreach (int step in Add(row, "goals_conceded_candidate", "GoalsConceded", FieldKind.Count, "basic", true)) yield return step;
            }
            if (!Matches(row, "appearances", selection.Appearances.Value) || !Matches(row, "goals", selection.Goals.Value) ||
                !Matches(row, "assists", selection.Assists.Value))
            {
                Result.Status = "basic_reference_not_matched";
                yield break;
            }
            Result.StageStatuses["basic_reference"] = "match";
            foreach (int step in Add(row, "minutes_candidate", "MinutesPlayed", FieldKind.Count, "minutes", true)) yield return step;
            if (row.Fields["minutes_candidate"].Value == null)
            {
                Result.Status = "minutes_candidate_unavailable";
                yield break;
            }
            foreach (int step in Add(row, "xa_candidate", "ExpectedAssists", FieldKind.Real, "advanced", true)) yield return step;
            foreach (int step in Add(row, "xgp_candidate", "ExpectedGoalsPrevented", FieldKind.SignedReal, "advanced", true)) yield return step;
            row.Status = "observed_row";
            Result.Status = "candidate_metrics_read";
        }

        private static bool Matches(StatsRow row, string name, int expected) =>
            row.Fields.TryGetValue(name, out var sample) && sample.Value == expected;

        private IEnumerable<int> Guard(IListLease list, int index, IEnumerable<int> sequence)
        {
            using (var steps = sequence.GetEnumerator())
            {
                while (true)
                {
                    if (!list.ContainsSameList() || !list.SameRow(index))
                    {
                        Changed("SeasonStatsList");
                        yield break;
                    }
                    if (!steps.MoveNext()) break;
                    yield return steps.Current;
                }
            }
        }

        private void Changed(string name)
        {
            InvalidateList(name, 0);
            Result.Status = "collection_changed";
        }
        public IEnumerable<int> ReadList(string name, string scope, string prefix, bool history)
        {
            using (var list = bindings.BindList("person." + name))
            {
                int count;
                var started = elapsed();
                for (int frame = 0; ; frame++)
                {
                    probe.Calls++;
                    count = list.Count();
                    if (count != -1 || mode == ReadMode.Immediate || frame >= MaxWaitFrames || elapsed() - started >= 250) break;
                    probe.WaitFrames++;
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
                    probe.Calls++;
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
                            probe.Calls++;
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
                    probe.Calls++;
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
            probe.StopBatch = true;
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
            return probe.Read("stats." + path, kind, value =>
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

    }
}
