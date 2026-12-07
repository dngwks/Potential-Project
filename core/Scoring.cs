using System;
using System.Collections.Generic;
using System.Linq;

namespace PotentialProject.Core
{
    public sealed record RelativeScore(double Percentile, double Z, double Reliability, double Score, double Raw, double NormalizedValue, double Exposure);
    public sealed record ReferenceDistribution(double PositionMedian, double PositionIqr, double GlobalMedian, double GlobalIqr);
    public sealed record PreviewOptions(int MinCohort, double CohortMinutesShare, double MinCoverage,
        double MinAreaCoverage, int MinRatedGames, IReadOnlyDictionary<string, double> ReliabilityK,
        IReadOnlyList<string> FullMask, string LiteMetric = null, double? ScoringAge = null,
        double? SeasonCa = null, double? CohortCa = null, double? TeammateIndex = null,
        double? RankIndex = null, double? ReputationIndex = null, ReferenceDistribution Reference = null);
    public sealed record AreaPreview(string Name, double? Score, int CoveredWeight, int BaseWeight, int CoreWeight);
    public sealed record EvaluationPreview(string Mode, string Reason, int CohortCount, double? BaseCoverage,
        double? CoreCoverage, double? Core, double? P, double? F, Grade? Grade,
        string MinutesEligibility, IReadOnlyDictionary<string, RelativeScore> Metrics,
        IReadOnlyList<string> Notes)
    {
        public double? RawPositionScore { get; init; }
        public double? CalibratedPositionScore { get; init; }
        public double? SpecialtyBonus { get; init; }
        public IReadOnlyList<AreaPreview> Areas { get; init; }
        public IReadOnlyDictionary<string, string> MetricIssues { get; init; }
        public string PolicyVersion => "r3-preview/1";
        public bool SettlementAllowed => false;
    }

    public static class Scoring
    {
        public static RelativeScore Relative(IReadOnlyList<double> scores, int subject, double exposure, double k, bool lower)
        {
            if (scores == null || scores.Count < 2 || subject < 0 || subject >= scores.Count ||
                scores.Any(x => !double.IsFinite(x)) || !double.IsFinite(exposure) || exposure <= 0 ||
                !double.IsFinite(k) || k <= 0) throw new ArgumentException("invalid_relative_sample");
            var sorted = scores.OrderBy(x => x).ToArray();
            double x = scores[subject];
            double median = Quantile(sorted, .5);
            double mad = Quantile(sorted.Select(value => Math.Abs(value - median)).OrderBy(value => value).ToArray(), .5);
            // Normal-consistent IQR fallback is an explicit preview convention.
            double scale = mad > 0 ? 1.4826 * mad : (Quantile(sorted, .75) - Quantile(sorted, .25)) / 1.349;
            double pct = 100 * (scores.Count(value => value < x) + .5 * (scores.Count(value => value == x) - 1)) / (scores.Count - 1);
            if (lower) pct = 100 - pct;
            double z = scale > 0 ? (x - median) / scale * (lower ? -1 : 1) : 0;
            if (scale == 0) pct = 50;
            double r = exposure / (exposure + k);
            double raw = .6 * pct + .4 * (50 + 50 * Math.Tanh(z / 3));
            return new RelativeScore(pct, z, r, 50 + r * (raw - 50), raw, x, exposure);
        }

        private static double Quantile(double[] sorted, double percentile)
        {
            double index = (sorted.Length - 1) * percentile;
            int left = (int)index;
            return sorted[left] + (sorted[(int)Math.Ceiling(index)] - sorted[left]) * (index - left);
        }

        public static string MinutesEligibility(int played, int available)
        {
            if (played < 0 || available <= 0 || played > available) return "invalid_minutes";
            if (played < 300) return "excluded";
            if (played < 600) return "reference_only";
            if (played < 900) return "score_only";
            double threshold = played < 1200 ? .60 : played < 1500 ? .50 : played < 1800 ? .40 : 0;
            return (double)played / available >= threshold ? "eligible_candidate" : "insufficient_share";
        }

        public static double Development(double p, double? age, double? gap, double? team)
        {
            if (p <= 50) return p;
            double multiplier = age switch
            {
                <= 15 => 1.75, < 17 => 1.6, < 18 => 1.5, < 19 => 1.3, < 20 => 1.2,
                < 21 => 1.15, < 22 => 1.1, < 23 => 1.05, _ => 1
            };
            return 50 + (p - 50) * (1 + (multiplier - 1) * Math.Clamp((p - 50) / 20, 0, 1)) *
                (1 - Math.Min(.10, Math.Max(0, (team ?? 100) - 100) * .0025)) * CaMultiplier(gap ?? 0);
        }

        private static double CaMultiplier(double gap)
        {
            double[] factors = { 1, .95, .90, .80, .65, .50, .35, .20, .10, .05 };
            double index = Math.Clamp((gap - 5) / 5, 0, 9);
            int left = (int)index;
            return factors[left] + (factors[(int)Math.Ceiling(index)] - factors[left]) * (index - left);
        }

        public static Grade GradeFor(double p, double f, bool adultTopTierWorldProof)
        {
            if (adultTopTierWorldProof && p >= 100 && f >= 100) return Grade.SPlus;
            if (p >= 85 && f >= 90) return Grade.S;
            if (p >= 75 && f >= 80) return Grade.A;
            if (p >= 60 && f >= 65) return Grade.B;
            return f >= 45 ? Grade.C : f >= 30 ? Grade.D : Grade.E;
        }
    }
}
