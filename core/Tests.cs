using System;
using System.Linq;
using System.Collections.Generic;
using PotentialProject.Core;

namespace PotentialProject.Core
{
    public static class Tests
    {
        private static int count;
        private static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException(label);
            count++;
            Console.WriteLine("PASS " + label);
        }

        public static void Run()
        {
            var tied = Scoring.Relative(new double[] { 5, 5, 8 }, 0, 900, 180, false);
            Check(tied.Percentile == 25, "ties use subject-excluded midrank");
            Check(Scoring.Relative(new double[] { 5, 5, 8 }, 0, 900, 180, true).Percentile == 75,
                "lower is better reverses percentile");
            Check(Scoring.Relative(new double[] { 0, 0, 0 }, 0, 1, 180, false).Score == 50,
                "all zero observations stay neutral");
            var fallback = Scoring.Relative(new double[] { 0, 0, 0, 2, 3 }, 4, 900, 180, false);
            Check(fallback.Z > 0 && fallback.Score > 50, "MAD zero uses nonzero IQR");
            Check(Scoring.Relative(new double[] { 0, 1 }, 1, 1, 180, false).Score <
                Scoring.Relative(new double[] { 0, 1 }, 1, 900, 180, false).Score, "sample shrinkage");
            Check(Scoring.MinutesEligibility(899, 2000) == "score_only" &&
                Scoring.MinutesEligibility(900, 1500) == "eligible_candidate" &&
                Scoring.MinutesEligibility(900, 1501) == "insufficient_share" &&
                Scoring.MinutesEligibility(1200, 2400) == "eligible_candidate" &&
                Scoring.MinutesEligibility(1500, 3750) == "eligible_candidate" &&
                Scoring.MinutesEligibility(1800, 5000) == "eligible_candidate", "minute boundary bands");
            Check(Scoring.Development(50, 15, -20, 50) == 50 && Scoring.Development(100, 15, null, null) > 100,
                "age does not rescue weak performance and F is not clamped to 100");
            Check(Scoring.Development(90, 23, 12.5, 140) < Scoring.Development(90, 23, 0, 100) &&
                Scoring.Development(90, 23, -5, 50) == 90, "CA and team penalties only");
            Check(Scoring.GradeFor(60, 65, false) == Grade.B && Scoring.GradeFor(75, 80, false) == Grade.A &&
                Scoring.GradeFor(85, 90, false) == Grade.S && Scoring.GradeFor(105, 110, false) == Grade.S &&
                Scoring.GradeFor(100, 100, true) == Grade.SPlus, "grade boundaries and S+ proof");
            Evaluate();
            Growth();
            Review();
            Console.WriteLine($"{count} Core checks passed.");
        }

        private static void Evaluate()
        {
            var scope = new SeasonScope("14", "26-27", "regular");
            var evidence = new Evidence("synthetic/1", new string('0', 64), "fixture/1", true, true, true, true, true);
            string[] mask = { "npg", "npxg", "op_xa", "op_key_pass", "aerial_rate", "aerial_wins", "pressure", "recovery" };
            var options = new PreviewOptions(3, .20, .50, .40, 5,
                mask.Append("rating").ToDictionary(id => id, _ => 180d), mask);
            SeasonPlayer Row(uint uid, int value, int age = 19)
            {
                var fields = mask.ToDictionary(id => id, id => id.EndsWith("_rate")
                    ? new Metric(MetricUnit.Ratio, value, 25, true)
                    : new Metric(MetricUnit.Total, value, null, true));
                fields["rating"] = new Metric(MetricUnit.Rating, 130 + value, 20, true);
                return new SeasonPlayer(new PlayerKey(uid, new DateOnly(2007, 1, 1)), scope,
                    Position.ST, 900, 1500, true, age, evidence, fields);
            }
            var input = new EvaluationInput(EvaluationContract.Schema, "synthetic_preview", "synthetic", scope, true, true,
                Row(1, 20), new List<SeasonPlayer> { Row(2, 10, 28), Row(3, 0), Row(4, 3) });
            var preview = Evaluator.Preview(input, options);
            Check(preview.Mode == "full_candidate" && preview.P > 50 && preview.CohortCount == 4 &&
                preview.Core > 50 && !preview.SettlementAllowed, "ST weighted full preview includes adult comparison and actual zeros");
            Check(preview.BaseCoverage > 0 && preview.BaseCoverage < 1 &&
                preview.CoreCoverage > 0 && preview.CoreCoverage < 1, "coverage uses original weights before normalization");
            Check(Evaluator.Preview(input with { CohortComplete = false }, options).Reason == "incomplete_cohort" &&
                Evaluator.Preview(input with { Cohort = new() { Row(2, 10) } }, options).Reason == "insufficient_cohort",
                "incomplete or undersized cohort defers");
            Check(Evaluator.Preview(input with { Cohort = new() { Row(2, 9), Row(2, 10) } }, options).Mode == "defer",
                "duplicate cohort identity rejected");
            Check(Evaluator.Preview(input with { Target = input.Target with
                { Evidence = evidence with { SingleActualPositionVerified = false } } }, options).Mode == "defer",
                "unknown position cannot fall back to Lite");
            var keepers = input with { Target = input.Target with { Position = Position.GK },
                Cohort = input.Cohort.Select(row => row with { Position = Position.GK }).ToList() };
            Check(Evaluator.Preview(keepers, options with { FullMask = Array.Empty<string>() }).Mode == "lite_candidate",
                "GK limited to Lite while xGP mapping unapproved");
            var before = Evaluator.Preview(input, options with { FullMask = Array.Empty<string>(), LiteMetric = "npg" });
            Check(before.Mode == "lite_candidate" &&
                Math.Abs(before.P.Value - (.85 * before.Metrics["rating"].Score + .15 * before.Metrics["npg"].Score)) < 1e-9,
                "Lite uses draft 85/15 shared mask");
            var centreBackMask = new[] { "tackles", "interception", "aerial_rate", "aerial_wins",
                "progressive_pass", "dribbles", "goal_error", "shot_error" };
            SeasonPlayer CentreBack(SeasonPlayer row)
            {
                var fields = new Dictionary<string, Metric>(row.Metrics);
                foreach (var id in centreBackMask.Where(id => !fields.ContainsKey(id)))
                    fields[id] = new Metric(MetricUnit.Total, id.EndsWith("_error") ?
                        row.Player.Uid - 1 : 25 - row.Player.Uid, null, true);
                return row with { Position = Position.CB, Metrics = fields };
            }
            var defence = Evaluator.Preview(input with { Target = CentreBack(input.Target),
                Cohort = input.Cohort.Select(CentreBack).ToList() },
                options with { FullMask = centreBackMask, ReliabilityK = centreBackMask.ToDictionary(id => id, _ => 180d) });
            Check(defence.Mode == "full_candidate" && defence.Metrics["goal_error"].Percentile == 100,
                "CB uses distinct areas and rewards fewer errors");
            var invalidRatio = input.Target.Metrics["aerial_rate"];
            input.Target.Metrics["aerial_rate"] = invalidRatio with { Numerator = 26 };
            Check(Evaluator.Preview(input, options).Mode == "lite_candidate", "invalid ratio blocks its Full area");
            input.Target.Metrics["aerial_rate"] = invalidRatio;
            string json = System.Text.Json.JsonSerializer.Serialize(input);
            using (var wire = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
                Check(Evaluator.Preview(EvaluationContract.Read(wire), options).P == preview.P,
                    "versioned JSON transport preserves normalized input");
            input.Cohort[0].Metrics.Remove("rating");
            input.Cohort[0].Metrics.Remove("npg");
            Check(Evaluator.Preview(input, options with { FullMask = Array.Empty<string>() }).Reason == "insufficient_rating_sample",
                "missing sample metric is not observed zero");
            Check(!EvaluationContract.CanPreview(input with { Schema = "potentialproject.g1.diagnostic/4" }) &&
                !EvaluationContract.CanPreview(input with { Usage = "evaluation_input", SourceStatus = "source_unverified" }) &&
                !EvaluationContract.CanSettle(input with { Usage = "evaluation_input", SourceStatus = "source_verified" }),
                "diagnostics and unverified input rejected; producer labels cannot authorize settlement");
            Check(!EvaluationContract.CanPreview(input with { Usage = "evaluation_input", SourceStatus = "source_verified" }),
                "real preview labels require independently reviewed input fingerprint");
            using var duplicate = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                "{\"Schema\":\"potentialproject.g1.diagnostic/4\",\"Schema\":\"potentialproject.evaluation/1\",\"Usage\":\"synthetic_preview\",\"SourceStatus\":\"synthetic\"}"));
            bool duplicateRejected = false;
            try { EvaluationContract.Read(duplicate); }
            catch (System.IO.InvalidDataException ex) { duplicateRejected = ex.Message == "duplicate_json_property"; }
            Check(duplicateRejected, "duplicate JSON property rejected before deserialization");
        }

        private static void Review()
        {
            using var samples = System.Text.Json.JsonDocument.Parse(ReviewRunner.Examples());
            var result = samples.RootElement.GetProperty("Result");
            Check(result.GetArrayLength() == 9 && !samples.RootElement.GetProperty("SettlementAllowed").GetBoolean(),
                "review has eight position examples and one deferred case, all preview only");
            Check(result[0].GetProperty("Decision").GetProperty("Mode").GetString() == "lite_candidate" &&
                result[8].GetProperty("Decision").GetProperty("Reason").GetString() == "incomplete_cohort",
                "review explains GK fallback and deferred cohort");
            Check(ReviewRunner.Simulate(null) == ReviewRunner.Simulate(null),
                "paired long-run simulation is byte-for-byte reproducible");
            using var distribution = System.Text.Json.JsonDocument.Parse(ReviewRunner.Distribution());
            Check(distribution.RootElement.GetProperty("Result").GetArrayLength() == 29,
                "review lists every R3 PA band including no-growth tails");
            var pa = new PaScenario("test", new PlayerKey(1, new DateOnly(2010, 1, 1)),
                "2030", Grade.S, 100, 160, 23, 4, 4, 4, true, false, true);
            var preview = PaPolicy.Preview(pa, true);
            Check(Math.Abs(preview.EffectiveProbabilities.Sum() - 1) < 1e-10 &&
                Math.Abs(preview.EffectiveProbabilities.Select((value, delta) => value * delta).Sum() -
                    preview.EffectiveExpected.Value) < 1e-10,
                "effective PA histogram agrees with expectation and includes suppressed growth");
        }

        private static void Growth()
        {
            Check(Enum.GetValues<Grade>().All(grade => Enumerable.Range(1, 200)
                .All(pa => PaPolicy.Probabilities(grade, pa).Sum() == 100)), "all PA rows sum to 100");
            var x = new PaScenario("career", new PlayerKey(1, new DateOnly(2007, 1, 1)),
                "2030", Grade.SPlus, 100, 129, 0, 0, 0, 0, true, true, true);
            Check(Math.Abs(PaPolicy.Preview(x).BaseExpected.Value - 4.51) < 1e-9 &&
                Math.Abs(PaPolicy.Preview(x with { Pa = 139 }).BaseExpected.Value - 3.95) < 1e-9 &&
                Math.Abs(PaPolicy.Preview(x with { Pa = 149 }).BaseExpected.Value - 3.55) < 1e-9,
                "preserve R3 actual expectations despite nominal target differences");
            Check(System.Text.Json.JsonSerializer.Serialize(PaPolicy.Preview(x, true)) ==
                System.Text.Json.JsonSerializer.Serialize(PaPolicy.Preview(x, true)) &&
                PaPolicy.Preview(x, true).BaseDraw == PaPolicy.Preview(x with { Pa = 140 }, true).BaseDraw &&
                PaPolicy.Preview(x, true).BaseDraw != PaPolicy.Preview(x, true).StreakDraw,
                "draws stable by career, player, slot, and purpose");
            Check(PaPolicy.Preview(x with { Pa = 200 }).Candidate == 200 &&
                PaPolicy.Preview(x with { Grade = Grade.B, Pa = 130 }).Candidate == 130 &&
                PaPolicy.Preview(x with { Grade = Grade.A, Pa = 149 }).Candidate <= 150 &&
                PaPolicy.Preview(x with { Grade = Grade.S, Pa = 169 }).Candidate == 169,
                "grade and global caps never lower current PA");
            var sustained = x with { Grade = Grade.S, Pa = 165, AStreak = 3, SStreak = 3, TopTierGradeStreak = 3 };
            Check(PaPolicy.Preview(sustained, true).EffectiveExpected > 0 &&
                PaPolicy.Preview(sustained with { AdultTopTier = false }, true).EffectiveExpected == 0 &&
                PaPolicy.Preview(sustained with { Pa = 170 }, true).EffectiveExpected == 0,
                "persistence exceptional cap only in top tier and below exception ceiling");
            Check(PaPolicy.Softcap(9) == 1 && PaPolicy.Softcap(10) == .9 && PaPolicy.Softcap(15) == .6 &&
                PaPolicy.Softcap(35) == .001 &&
                Math.Abs(PaPolicy.Preview(x with { AttributedGrowth = 35 }, true).EffectiveExpected.Value - .00451) < 1e-9,
                "softcap blocks probability mass once without scaling drawn gain");
            Check(PaPolicy.Preview(x with { Ca = 150 }).Candidate == null &&
                PaPolicy.Preview(x with { WorldProof = false }).Candidate == null &&
                PaPolicy.Preview(x with { Pa = -9 }).Candidate == null &&
                PaPolicy.Preview(x with { EligibleCandidate = false }).Candidate == null &&
                !PaPolicy.Preview(x).SettlementAllowed, "invalid PA, unproved eligibility, and writes blocked");
        }
    }
}
