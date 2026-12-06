using System;
using System.Diagnostics;
using FM.UI;
using FM.UI.VisualFunctions;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SI.Bindable;
using SI.Core;

namespace PotentialProject.G1
{
    internal sealed class ProbeBindings : IDisposable
    {
        private readonly Bindings bindings;
        private Bindings.Key root;
        private readonly Il2CppSystem.Object owner = new Il2CppSystem.Object();
        private readonly Bindings.ValueChangedCallback callback;
        public int Reads { get; private set; }

        public ProbeBindings(Bindings bindings)
        {
            this.bindings = bindings;
            callback = DelegateSupport.ConvertDelegate<Bindings.ValueChangedCallback>(
                new Action<Bindings.Key, TypedValue>((key, value) => { }));
            var path = Span("potentialProjectG1_" + Guid.NewGuid().ToString("N"));
            root = bindings.Create(ref path,
                Bindings.NodeFlags.Default);
        }

        private static Il2CppSystem.ReadOnlySpan<char> Span(string path)
        {
            return new Il2CppSystem.ReadOnlySpan<char>(new Il2CppStructArray<char>(path.ToCharArray()));
        }

        // Set only probe-owned binding nodes. Never call a setter on a game reference.
        public void SetLocal(string name, TypedValue value)
        {
            var path = Span(name);
            bindings.Set(ref root, ref path, value, Bindings.NodeFlags.Default, Bindings.SetFlags.Default);
        }

        public T Read<T>(string path, Func<TypedValue, T> decode, bool global = false)
        {
            var span = Span(path);
            var key = global ? bindings.Bind(ref span, owner, callback)
                : bindings.Bind(ref root, ref span, owner, callback);
            Reads++;
            try
            {
                var value = bindings.Get(ref key);
                return value == null || value.IsNull ? default(T) : decode(value);
            }
            finally
            {
                bindings.Unbind(ref key, callback);
            }
        }

        public static string Date(TypedValue value)
        {
            var date = FM.GamePlugin.GameDate.ToDateTime(GameDateFunctions.GetGameDate(value));
            var managed = new System.DateTime(date.Ticks);
            return managed.Year >= 1900 && managed.Year < 2200 ? managed.ToString("yyyy-MM-dd") : null;
        }

        public void Dispose() => bindings.Remove(ref root);
    }

    internal sealed class FmSource : IPlayerSource
    {
        private readonly Bindings bindings;
        private readonly Stopwatch timer = new Stopwatch();
        private const int MaxRows = 128;

        public FmSource(Bindings bindings) => this.bindings = bindings;

        public PlayerResult Read(int uid)
        {
            timer.Restart();
            using (var probe = new ProbeBindings(bindings))
            {
                var result = new PlayerResult();
                try
                {
                    var person = new PersonReference(uid);
                    probe.SetLocal("person", TypedValue.Create<Il2CppSystem.Object>(person));
                    var returned = Number(probe, "person.UniqueId");
                    if (!returned.HasValue || returned <= 0 || returned > int.MaxValue ||
                        returned != Math.Truncate(returned.Value))
                    {
                        result.Status = "uid_unresolved";
                        result.Reason = "person.UniqueId";
                        return result;
                    }

                    result.ReturnedUid = (int)returned.Value;
                    if (result.ReturnedUid != uid) return result;

                    result.TeamId = Number(probe, "person.Team.UniqueId");
                    result.ClubId = Number(probe, "person.Team.Club.UniqueId");
                    try { result.DateOfBirth = probe.Read("person.DateOfBirth", ProbeBindings.Date); }
                    catch (Exception ex) { result.Reason = "person.DateOfBirth:" + ex.GetType().Name; }
                    if (result.DateOfBirth == null && result.Reason == null)
                        result.Reason = "person.DateOfBirth:unavailable";

                    ReadRows(probe, result, "SeasonStatsList", "competition_candidate", "", false);
                    if (!result.StopBatch)
                        ReadRows(probe, result, "CareerStatsPerSeason", "career_season_team", "SeasonStats.", true);
                    if (!result.StopBatch)
                        ReadRows(probe, result, "CareerStatsPerSeasonLeagueOnly", "career_league_category",
                            "SeasonStatLeagueOnly.", true);
                    result.Status = result.StopBatch ? "collection_changed" : "uid_resolved";
                    return result;
                }
                catch (TimeoutException)
                {
                    result.Status = "timeout";
                    result.Reason = "cooperative_player_budget";
                    result.StopBatch = true;
                    return result;
                }
                catch (Exception ex)
                {
                    result.Status = "query_failed";
                    result.Reason = ex.GetType().Name;
                    result.StopBatch = true;
                    return result;
                }
                finally
                {
                    result.BindingReads = probe.Reads;
                }
            }
        }

        private void Budget()
        {
            if (timer.ElapsedMilliseconds >= 250)
                throw new TimeoutException("Cooperative per-player budget exceeded.");
        }

        private double? Number(ProbeBindings probe, string path)
        {
            Budget();
            return probe.Read<double?>(path, value =>
            {
                var numeric = value.TryCast<NumericTypedValue>();
                if (numeric != null && numeric.TryGet<double>(out var number)) return number;
                if (value.TryGet<bool>(out var flag)) return flag ? 1d : 0d;
                return null;
            });
        }

        private void ReadRows(ProbeBindings probe, PlayerResult result, string listName, string scope,
            string prefix, bool historical)
        {
            Budget();
            Il2CppSystem.Collections.IList list;
            try
            {
                list = probe.Read("person." + listName,
                    value => value.Get()?.TryCast<Il2CppSystem.Collections.IList>());
            }
            catch (Exception ex)
            {
                result.Rows.Add(new StatsRow
                {
                    Source = "person." + listName, Scope = scope, Index = -1,
                    Status = "query_failed:" + ex.GetType().Name
                });
                return;
            }
            var collection = list?.TryCast<Il2CppSystem.Collections.ICollection>();
            int count = collection?.Count ?? -1;
            if (count <= 0 || count > MaxRows)
            {
                result.Rows.Add(new StatsRow
                {
                    Source = "person." + listName, Scope = scope, Index = -1,
                    Status = count < 0 ? "unavailable" : count == 0 ? "row_missing" : "row_limit"
                });
                return;
            }

            for (int index = 0; index < count; index++)
            {
                Budget();
                var row = new StatsRow { Source = "person." + listName, Scope = scope, Index = index, Status = "observed_row" };
                result.Rows.Add(row);
                if (collection.Count != count)
                {
                    row.Status = "collection_changed";
                    result.StopBatch = true;
                    return;
                }
                var item = list[index];
                if (item == null)
                {
                    row.Status = "row_missing";
                    continue;
                }
                probe.SetLocal("stats", item.TryCast<TypedValue>() ?? TypedValue.Create<Il2CppSystem.Object>(item));
                try
                {
                    AddMetadata(probe, row, historical);
                    Add(probe, row, "appearances", "Appearances", "matches");
                    Add(probe, row, "goals", "Goals", "count");
                    Add(probe, row, "assists", prefix + "Assists", "count");
                    Add(probe, row, "rating", prefix + "AverageRating", "rating", !historical);
                    if (!historical) Add(probe, row, "clean_sheets", "CleanSheets", "matches");
                    Add(probe, row, "minutes_candidate", prefix + "MinutesPlayed", "minutes", true);
                    Add(probe, row, "rated_matches_candidate", prefix + "RatedGames", "matches", true);
                    Add(probe, row, "xa_candidate", prefix + "ExpectedAssists", "xa", true);
                    Add(probe, row, "xg_candidate", prefix + "ExpectedGoals", "xg", true);
                    Add(probe, row, "xgp_candidate", prefix + "ExpectedGoalsPrevented", "xgp", true);
                    Add(probe, row, "progressive_passes_candidate", prefix + "ProgressivePasses", "count", true);
                    Add(probe, row, "progressive_passes_per90_candidate", prefix + "ProgressivePassesPer90", "per90", true);
                    Add(probe, row, "interceptions_candidate", prefix + "Interceptions", "count", true);
                    Add(probe, row, "tackle_attempts_candidate", prefix + "TackleAttempts", "count", true);
                    Add(probe, row, "tackle_completions_candidate", prefix + "TackleCompleted", "count", true);
                    Add(probe, row, "pass_attempts_candidate", prefix + "PassesAttempted", "count", true);
                    Add(probe, row, "pass_completions_candidate", prefix + "PassesCompleted", "count", true);
                    Add(probe, row, "saves_candidate", prefix + "Saves", "count", true);
                    Add(probe, row, "save_percentage_candidate", prefix + "TotalSavePercentage", "percent_candidate", true);
                    Add(probe, row, "shots_faced_candidate", prefix + "ShotsFaced", "count", true);
                    Add(probe, row, "shots_on_target_faced_candidate", prefix + "ShotsOnTargetFaced", "count", true);
                }
                catch (TimeoutException)
                {
                    row.Status = "partial";
                    throw;
                }
                finally
                {
                    probe.SetLocal("stats", TypedValue.Null);
                }
            }
        }

        private void AddMetadata(ProbeBindings probe, StatsRow row, bool historical)
        {
            if (historical)
            {
                Add(probe, row, "season_year", "SeasonYear", "year");
                Add(probe, row, "club_id", "Team.Club.UniqueId", "id");
                Add(probe, row, "team_is_nation_candidate", "Team.IsNation", "flag", true);
            }
            else
            {
                Add(probe, row, "competition_unique_id", "Competition.UniqueId", "reference_id");
                Add(probe, row, "competition_is_friendly", "Competition.IsFriendly", "flag");
                Add(probe, row, "club_id_candidate", "Team.Club.UniqueId", "id", true);
                Add(probe, row, "season_year_candidate", "SeasonYear", "year", true);
                Add(probe, row, "season_instance_candidate", "Season.UniqueId", "reference_id", true);
                Add(probe, row, "stage_candidate", "Stage.UniqueId", "reference_id", true);
            }
        }

        private void Add(ProbeBindings probe, StatsRow row, string name, string path, string unit, bool candidate = false)
        {
            try
            {
                row.Fields.Add(name, Sample.Read(Number(probe, "stats." + path), path, unit, candidate));
            }
            catch (Exception ex) when (!(ex is TimeoutException))
            {
                row.Fields.Add(name, new Sample { Source = path, Unit = unit, Status = "query_failed:" + ex.GetType().Name });
            }
        }
    }
}
