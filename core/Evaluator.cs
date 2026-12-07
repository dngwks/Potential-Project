using System;
using System.Collections.Generic;
using System.Linq;

namespace PotentialProject.Core
{
    public static class Evaluator
    {
        private static readonly HashSet<string> Lower = new(StringComparer.Ordinal)
        { "goal_error", "shot_error", "risky_loss", "adjusted_loss", "foul_card_pk", "foul_card" };
        private static readonly HashSet<string> UnresolvedMetrics = new(StringComparer.Ordinal)
        { "finishing", "risk_pass", "adjusted_loss", "foul_card_pk", "foul_card", "block_aerial",
          "tackle_interception", "cross_aerial", "interception_recovery", "xgp90", "xgp_per_shot" };

        public static EvaluationPreview Preview(EvaluationInput input, PreviewOptions options,
            IReadOnlyDictionary<string, string> independentSpecialties = null)
        {
            var notes = new List<string> { "draft_policy_preview" };
            var metrics = new Dictionary<string, RelativeScore>(StringComparer.Ordinal);
            var issues = new Dictionary<string, string>(StringComparer.Ordinal);
            AreaPreview[] areaReport = Array.Empty<AreaPreview>();
            string minutes = null;
            int count = 0;
            double? baseCoverage = null, coreCoverage = null;
            EvaluationPreview Defer(string reason) => new("defer", reason, count, baseCoverage, coreCoverage,
                null, null, null, null, minutes, metrics, notes) { Areas = areaReport, MetricIssues = issues };

            if (!EvaluationContract.CanPreview(input)) return Defer("unsupported_evaluation_input");
            if (!ValidOptions(options)) return Defer("invalid_preview_options");
            var target = input.Target;
            if (!input.EndedAdultRegularSeason || !ValidScope(input.Scope)) return Defer("stage_or_season_unproven");
            if (!ValidPlayer(target, input.Scope) || target.AgeAtWindow < 0) return Defer("invalid_target_evidence");
            if (target.AgeAtWindow >= 23) return Defer("age_outside_scope");
            minutes = Scoring.MinutesEligibility(target.Minutes, target.AvailableMinutes);
            if (minutes is "excluded" or "reference_only") return Defer("insufficient_minutes");
            if (!input.CohortComplete || input.Cohort == null) return Defer("incomplete_cohort");

            var rows = input.Cohort;
            if (rows.Any(row => !ValidPlayer(row, input.Scope) || row.Position != target.Position) ||
                rows.Select(row => row.Player.Uid).Distinct().Count() != rows.Count ||
                rows.Any(row => row.Player.Uid == target.Player.Uid))
                return Defer("invalid_or_duplicate_cohort");
            double share(SeasonPlayer row) => (double)row.Minutes / row.AvailableMinutes;
            if (share(target) < options.CohortMinutesShare) return Defer("target_below_cohort_sample");
            var sample = rows.Where(row => share(row) >= options.CohortMinutesShare).Prepend(target).ToArray();
            count = sample.Length;
            if (count < options.MinCohort) return Defer("insufficient_cohort");

            var areas = PositionWeights.Tables[target.Position];
            var mask = new HashSet<string>(options.FullMask ?? Array.Empty<string>(), StringComparer.Ordinal);
            var known = areas.SelectMany(area => area.Weights.Keys).ToHashSet(StringComparer.Ordinal);
            if (!mask.IsSubsetOf(known)) return Defer("unknown_full_mask_metric");
            foreach (string id in mask.OrderBy(key => key, StringComparer.Ordinal))
            {
                if (UnresolvedMetrics.Contains(id)) issues[id] = "mapping_or_policy_unapproved";
                else if (Score(sample, id, options, out var score, out string issue)) metrics[id] = score;
                else issues[id] = issue;
            }
            int Covered(Area area) => area.Weights.Where(pair => metrics.ContainsKey(pair.Key)).Sum(pair => pair.Value);
            double? AreaScore(Area area) => Covered(area) == 0 ? null :
                area.Weights.Where(pair => metrics.ContainsKey(pair.Key))
                    .Sum(pair => pair.Value * metrics[pair.Key].Score) / Covered(area);
            areaReport = areas.Select(area => new AreaPreview(area.Name, AreaScore(area),
                Covered(area), area.Base, area.Core)).ToArray();
            baseCoverage = areas.Sum(area => area.Base * Covered(area)) / 10000d;
            coreCoverage = areas.Sum(area => area.Core * Covered(area)) / 10000d;
            // R3 GK xGP mapping remains unapproved even if supplied by a caller.
            bool full = target.Position != Position.GK && baseCoverage >= options.MinCoverage && coreCoverage >= options.MinCoverage &&
                areas.All(area => Covered(area) >= 100 * options.MinAreaCoverage &&
                    area.Weights.Keys.Count(metrics.ContainsKey) >= 2);

            double p;
            double? core = null, rawPosition = null, calibrated = null, specialty = null;
            if (full)
            {
                rawPosition = areas.Sum(area => area.Base * AreaScore(area).Value) / 100;
                core = areas.Sum(area => area.Core * AreaScore(area).Value) / 100;
                calibrated = p = Calibrate(rawPosition.Value, options.Reference);
                if (options.Reference == null) notes.Add("position_reference_missing");
                double bonus = Specialty(sample, options, independentSpecialties);
                if (independentSpecialties == null) notes.Add("specialty_independence_not_supplied");
                specialty = Math.Clamp((core.Value - 60) / 20, 0, 1) * bonus;
                p = Math.Clamp(p + specialty.Value, 0, 110);
            }
            else
            {
                notes.Add(target.Position == Position.GK ? "gk_full_mapping_unapproved" : "full_coverage_insufficient");
                if (!Score(sample, "rating", options, out var rating, out string ratingIssue))
                {
                    issues["rating"] = ratingIssue;
                    return Defer("insufficient_rating_sample");
                }
                metrics["rating"] = rating;
                p = rating.Score;
                if (options.LiteMetric is string basic)
                {
                    if (!known.Contains(basic) || UnresolvedMetrics.Contains(basic))
                        issues[basic] = "mapping_or_policy_unapproved";
                    else if (Score(sample, basic, options, out var basicScore, out string basicIssue))
                    {
                        metrics[basic] = basicScore;
                        p = .85 * p + .15 * basicScore.Score;
                    }
                    else issues[basic] = basicIssue;
                }
                if (p == rating.Score && !metrics.ContainsKey(options.LiteMetric ?? ""))
                    notes.Add("rating_only");
            }

            double? gap = options.SeasonCa - options.CohortCa;
            double? team = .5 * options.TeammateIndex + .3 * options.RankIndex + .2 * options.ReputationIndex;
            if (gap == null) notes.Add("ca_neutral_missing");
            if (team == null) notes.Add("team_neutral_missing");
            if (options.ScoringAge == null) notes.Add("age_neutral_missing");
            double f = Scoring.Development(p, options.ScoringAge, gap, team);
            return new EvaluationPreview(full ? "full_candidate" : "lite_candidate", null, count, baseCoverage,
                coreCoverage, core, p, f, Scoring.GradeFor(p, f, false), minutes, metrics, notes)
            {
                Areas = areaReport, MetricIssues = issues, RawPositionScore = rawPosition,
                CalibratedPositionScore = calibrated, SpecialtyBonus = specialty
            };
        }

        private static bool ValidScope(SeasonScope scope) => scope != null &&
            !string.IsNullOrWhiteSpace(scope.Competition) && !string.IsNullOrWhiteSpace(scope.Season) &&
            !string.IsNullOrWhiteSpace(scope.RegularStages);

        private static bool ValidPlayer(SeasonPlayer row, SeasonScope scope) =>
            row?.Player != null && row.Player.Uid > 0 && row.Player.BirthDate.Year >= 1850 &&
            row.Scope == scope && Enum.IsDefined(row.Position) && row.SameLeagueAfterWindow && row.Metrics != null &&
            row.AvailableMinutes > 0 && row.Minutes > 0 && row.Minutes <= row.AvailableMinutes &&
            row.Evidence is { IdentityVerified: true, RegularScopeVerified: true, MinutesVerified: true,
                MembershipVerified: true, SingleActualPositionVerified: true } evidence &&
            !string.IsNullOrWhiteSpace(evidence.ProviderVersion) && !string.IsNullOrWhiteSpace(evidence.FieldMapVersion) &&
            evidence.ArtifactSha256?.Length == 64 && evidence.ArtifactSha256.All(Uri.IsHexDigit);

        private static bool ValidOptions(PreviewOptions options) => options != null && options.MinCohort >= 2 &&
            options.CohortMinutesShare is >= 0 and <= 1 && options.MinCoverage is > 0 and <= 1 &&
            options.MinAreaCoverage is > 0 and <= 1 && options.MinRatedGames > 0 && options.ReliabilityK != null &&
            (options.ScoringAge == null || options.ScoringAge is >= 0 and <= 100) &&
            ValidRange(options.SeasonCa, 1, 200) && ValidRange(options.CohortCa, 1, 200) &&
            ValidRange(options.TeammateIndex, 0, 1000) && ValidRange(options.RankIndex, 0, 1000) &&
            ValidRange(options.ReputationIndex, 0, 1000) &&
            (options.Reference == null ||
                ValidRange(options.Reference.PositionMedian, 0, 100) && ValidRange(options.Reference.GlobalMedian, 0, 100) &&
                options.Reference.PositionIqr is > 0 and <= 100 && options.Reference.GlobalIqr is > 0 and <= 100);

        private static bool ValidRange(double? value, double min, double max) =>
            !value.HasValue || value.Value >= min && value.Value <= max;

        private static bool Score(SeasonPlayer[] sample, string id, PreviewOptions options, out RelativeScore score, out string issue)
        {
            score = null;
            issue = "reliability_k_missing_or_invalid";
            if (!options.ReliabilityK.TryGetValue(id, out double k) || !double.IsFinite(k) || k <= 0) return false;
            var values = new double[sample.Length];
            double subjectExposure = 0;
            MetricUnit unit = id == "rating" ? MetricUnit.Rating :
                id.EndsWith("_rate", StringComparison.Ordinal) || id == "xgp_per_shot" ? MetricUnit.Ratio : MetricUnit.Total;
            for (int i = 0; i < sample.Length; i++)
            {
                string origin = i == 0 ? "target_" : "cohort_";
                if (!sample[i].Metrics.TryGetValue(id, out var metric) || metric == null)
                { issue = origin + "missing"; return false; }
                if (!metric.Verified) { issue = origin + "unverified"; return false; }
                if (metric.Unit != unit) { issue = origin + "wrong_unit"; return false; }
                if (!double.IsFinite(metric.Numerator) ||
                    metric.Numerator < 0 && id != "xgp90" && id != "xgp_per_shot")
                { issue = origin + "invalid_value"; return false; }
                int exposure = unit == MetricUnit.Total ? sample[i].Minutes : metric.Denominator.GetValueOrDefault();
                if (exposure <= 0 || unit == MetricUnit.Total && metric.Denominator.HasValue)
                { issue = origin + "invalid_denominator"; return false; }
                if (unit == MetricUnit.Rating && exposure < options.MinRatedGames)
                { issue = origin + "too_few_rated_games"; return false; }
                if (unit == MetricUnit.Rating && (metric.Numerator <= 0 || metric.Numerator / exposure > 10) ||
                    unit == MetricUnit.Ratio && id != "xgp_per_shot" && metric.Numerator > exposure)
                { issue = origin + "invalid_value"; return false; }
                values[i] = metric.Numerator / exposure * (unit == MetricUnit.Total ? 90 : 1);
                if (!double.IsFinite(values[i])) { issue = origin + "invalid_value"; return false; }
                if (i == 0) subjectExposure = exposure;
            }
            issue = null;
            score = Scoring.Relative(values, 0, subjectExposure, k, Lower.Contains(id));
            return true;
        }

        private static double Calibrate(double basis, ReferenceDistribution reference)
        {
            if (reference == null) return basis;
            double target = reference.GlobalMedian + (basis - reference.PositionMedian) *
                Math.Clamp(reference.GlobalIqr / reference.PositionIqr, .75, 1.25);
            return Math.Clamp(basis + Math.Clamp(.3 * (target - basis), -5, 5), 0, 100);
        }

        // Supplying a map opts into the draft scenario and attests that its metrics are independent.
        private static double Specialty(SeasonPlayer[] sample, PreviewOptions options,
            IReadOnlyDictionary<string, string> independent)
        {
            if (independent == null) return 0;
            var known = PositionWeights.Tables.Values.SelectMany(table => table)
                .SelectMany(area => area.Weights.Keys).ToHashSet(StringComparer.Ordinal);
            var groups = new Dictionary<string, List<double>>(StringComparer.Ordinal);
            foreach (var pair in independent)
            {
                if (!known.Contains(pair.Key) || string.IsNullOrWhiteSpace(pair.Value) ||
                    UnresolvedMetrics.Contains(pair.Key) || pair.Key == "pass_volume" ||
                    !Score(sample, pair.Key, options, out var score, out _)) continue;
                double bonus = Math.Clamp(score.Z - 2, 0, 6) *
                    Math.Clamp((score.Percentile - 90) / 9, 0, 1) * score.Reliability;
                if (!groups.TryGetValue(pair.Value, out var scores))
                    groups[pair.Value] = scores = new List<double>();
                scores.Add(bonus);
            }
            return Math.Min(10, groups.Values.Select(scores => Math.Min(6, scores.OrderByDescending(x => x)
                .Take(3).Select((x, i) => x * (i == 0 ? 1 : i == 1 ? .2 : .1)).Sum()))
                .OrderByDescending(x => x)
                .Select((x, i) => x * (i == 0 ? 1 : i == 1 ? .75 : i == 2 ? .5 : .25)).Sum());
        }
    }
}
