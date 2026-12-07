using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PotentialProject.Core
{
    public sealed record PaReviewOptions(string Career, string AnnualSlot, int Ca, int Pa,
        int AttributedGrowth, int AStreak, int SStreak, int TopTierGradeStreak, bool AdultTopTier,
        bool CombinedDraftScenario);
    public sealed record SimulationOptions(string Seed, int Trials, int Seasons, int InitialPa,
        int InitialAttributedGrowth, Grade[] GradePattern, bool AdultTopTier);

    public static class ReviewRunner
    {
        private static readonly JsonSerializerOptions Settings = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private static readonly string[] Confirmed = {
            "adult_regular_league_scope", "no_pa_decrease", "absolute_pa_limit_200", "settlement_disabled"
        };
        private static readonly string[] Draft = {
            "cohort_size_exposure_and_mask", "position_weights_and_reliability", "environment_and_grade_thresholds",
            "growth_distributions_annual_limits_and_policy_order"
        };

        public static string Evaluate(string[] paths, string optionsPath, string paPath)
        {
            if (paths == null || paths.Length == 0) throw new ArgumentException("evaluation_input_required");
            var options = Load<PreviewOptions>(optionsPath);
            var pa = paPath == null || paPath.Length == 0 ? null : Load<PaReviewOptions>(paPath);
            return Report("evaluation", paths.Select(path =>
            {
                using var source = File.OpenRead(path);
                var input = EvaluationContract.Read(source);
                return Review(input, options, pa);
            }).ToArray());
        }

        private static object Review(EvaluationInput input, PreviewOptions options, PaReviewOptions pa)
        {
            var result = Evaluator.Preview(input, options);
            PaPreview growth = null;
            if (pa != null && result.Grade.HasValue)
                growth = PaPolicy.Preview(new PaScenario(pa.Career, input.Target.Player, pa.AnnualSlot,
                    result.Grade.Value, pa.Ca, pa.Pa, pa.AttributedGrowth, pa.AStreak, pa.SStreak,
                    pa.TopTierGradeStreak, pa.AdultTopTier, false,
                    result.MinutesEligibility == "eligible_candidate"), pa.CombinedDraftScenario);

            return new
            {
                Player = input.Target?.Player, input.Scope, Position = input.Target?.Position,
                Decision = result, Growth = growth,
                GrowthStatus = pa == null ? "pa_options_not_supplied" :
                    growth == null ? "evaluation_deferred" : growth.Status
            };
        }

        public static string Examples()
        {
            var pa = new PaReviewOptions("synthetic-career", "2030", 90, 115, 0, 0, 0, 0, false, false);
            var sample = Enum.GetValues<Position>().Select(position =>
            {
                var pair = Example(position);
                return Review(pair.Input, pair.Options, pa);
            }).ToList();
            var boundary = Example(Position.ST);
            sample.Add(Review(boundary.Input with { CohortComplete = false }, boundary.Options, pa));
            return Report("synthetic_examples", sample);
        }

        public static string Fixture(string position, bool options)
        {
            var example = Example(Enum.Parse<Position>(position, true));
            // Existing evaluation/1 wire contract serializes enums numerically.
            return options ? JsonSerializer.Serialize(example.Options, Settings) :
                JsonSerializer.Serialize(example.Input, new JsonSerializerOptions { WriteIndented = true });
        }

        private static (EvaluationInput Input, PreviewOptions Options) Example(Position position)
        {
            var scope = new SeasonScope("synthetic-league", "2029-30", "regular");
            var evidence = new Evidence("synthetic/1", new string('0', 64), "synthetic-fields/1",
                true, true, true, true, true);
            var mask = PositionWeights.Tables[position].SelectMany(area => area.Weights.Keys)
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
            SeasonPlayer Row(int id)
            {
                var fields = new Dictionary<string, Metric>();
                int value = id == 1 ? 20 : 3 + (id * 7 % 17);
                foreach (var key in mask)
                {
                    bool rate = key.EndsWith("_rate", StringComparison.Ordinal) || key == "xgp_per_shot";
                    bool error = key is "goal_error" or "shot_error" or "risky_loss" or "adjusted_loss";
                    fields.Add(key, new Metric(rate ? MetricUnit.Ratio : MetricUnit.Total,
                        error ? 25 - value : value, rate ? 30 : null, true));
                }
                // A synthetic tie and a known denominator exercise shared masks and sample shrinkage.
                fields.Add("rating", new Metric(MetricUnit.Rating, 125 + value, 20, true));
                return new SeasonPlayer(new PlayerKey((uint)id, new DateOnly(id == 1 ? 2010 : 2002, 1, 1)), scope,
                    position, 1800, 3000, true, id == 1 ? 19 : 27, evidence, fields);
            }
            var input = new EvaluationInput(EvaluationContract.Schema, "synthetic_preview", "synthetic", scope,
                true, true, Row(1), Enumerable.Range(2, 34).Select(Row).ToList());
            var options = new PreviewOptions(30, .2, .70, .45, 5, mask.Append("rating")
                .ToDictionary(id => id, id => id == "rating" || id.EndsWith("_rate", StringComparison.Ordinal) ? 10d : 180d),
                mask, ScoringAge: 19, SeasonCa: 110, CohortCa: 100, TeammateIndex: 110, RankIndex: 105, ReputationIndex: 105);
            return (input, options);
        }

        public static string Distribution()
        {
            var rows = new List<object>();
            foreach (Grade grade in Enum.GetValues<Grade>().Where(grade => grade >= Grade.B))
            {
                for (int start = 1; start <= 200;)
                {
                    var weights = PaPolicy.Probabilities(grade, start);
                    int end = start;
                    while (end < 200 && PaPolicy.Probabilities(grade, end + 1).SequenceEqual(weights)) end++;
                    rows.Add(new { Grade = grade, FromPa = start, ToPa = end, ProbabilitiesPercent = weights,
                        ExpectedIncrease = weights.Select((weight, gain) => weight * gain / 100d).Sum() });
                    start = end + 1;
                }
            }
            return Report("base_pa_distributions", rows);
        }

        public static string Simulate(string path)
        {
            var options = string.IsNullOrEmpty(path)
                ? new SimulationOptions("synthetic-simulation", 256, 16, 120, 0, new[] { Grade.A, Grade.S, Grade.S }, true)
                : Load<SimulationOptions>(path);
            if (string.IsNullOrWhiteSpace(options.Seed) || options.Trials is < 1 or > 10000 ||
                options.Seasons is < 1 or > 50 || options.InitialPa is < 1 or > 200 ||
                options.InitialAttributedGrowth is < 0 or > 200 || options.GradePattern == null ||
                options.GradePattern.Length == 0 || options.GradePattern.Any(grade => !Enum.IsDefined(grade) ||
                    grade == Grade.SPlus && !options.AdultTopTier))
                throw new ArgumentException("invalid_simulation_options");

            return Report("paired_pa_simulation", new { Options = options, BaseOnly = Scenario(options, false),
                CombinedDraft = Scenario(options, true), Assumptions = new[] {
                    "grade_pattern_repeats", "consecutive_valid_seasons_no_gaps", "fixed_ca_one",
                    "simulated_splus_assumes_world_proof", "same_draw_keys_in_both_scenarios"
                }});
        }

        private static object Scenario(SimulationOptions options, bool combined)
        {
            var state = Enumerable.Repeat(options.InitialPa, options.Trials).ToArray();
            var series = new List<object>();
            int a = 0, s = 0;
            for (int season = 0; season < options.Seasons; season++)
            {
                Grade grade = options.GradePattern[season % options.GradePattern.Length];
                a = grade >= Grade.A ? a + 1 : 0;
                s = grade >= Grade.S ? s + 1 : 0;
                int topStreak = !options.AdultTopTier ? 0 : grade == Grade.S ? s : a;
                int increased = 0;
                double expected = 0, retention = 0, streakChance = 0;
                for (int i = 0; i < state.Length; i++)
                {
                    int before = state[i];
                    var scenario = new PaScenario(options.Seed, new PlayerKey((uint)i + 1, new DateOnly(2010, 1, 1)),
                        season.ToString(System.Globalization.CultureInfo.InvariantCulture), grade, 1, before,
                        options.InitialAttributedGrowth + before - options.InitialPa, a, s, topStreak,
                        options.AdultTopTier, grade == Grade.SPlus, true);
                    var preview = PaPolicy.Preview(scenario, combined);
                    state[i] = preview.Candidate ?? throw new InvalidOperationException(preview.Status);
                    if (state[i] > before) increased++;
                    expected += preview.EffectiveExpected.Value;
                    retention += preview.SoftcapRetention.Value;
                    streakChance += preview.StreakProbability.Value;
                }
                series.Add(new { Season = season + 1, Grade = grade, AStreak = a, SStreak = s, Increased = increased,
                    MeanPa = state.Average(), MeanExpectedIncrease = expected / state.Length,
                    MeanRetention = retention / state.Length, MeanStreakProbability = streakChance / state.Length });
            }
            return new { Seasons = series, FinalPa = state.GroupBy(pa => pa).OrderBy(group => group.Key)
                .Select(group => new { Pa = group.Key, Count = group.Count() }).ToArray() };
        }

        private static T Load<T>(string path) where T : class
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, Settings) ?? throw new InvalidDataException("missing_review_options");
        }

        private static string Report(string mode, object result) => JsonSerializer.Serialize(new
        {
            Schema = "potentialproject.review/1", Mode = mode, Usage = "offline_review_only",
            SettlementAllowed = false, ConfirmedConstraints = Confirmed, DraftScenarios = Draft, Result = result
        }, Settings);
    }
}
