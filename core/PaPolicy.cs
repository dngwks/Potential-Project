using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PotentialProject.Core
{
    public sealed record PaScenario(string Career, PlayerKey Player, string AnnualSlot, Grade Grade,
        int Ca, int Pa, int AttributedGrowth, int AStreak, int SStreak, int TopTierGradeStreak,
        bool AdultTopTier, bool WorldProof, bool EligibleCandidate);
    public sealed record PaPreview(string Status, int Before, int? Candidate, double? BaseExpected,
        double? EffectiveExpected, double? BaseDraw, double? StreakDraw, double? SoftcapDraw)
    {
        public IReadOnlyList<int> BaseProbabilitiesPercent { get; init; }
        public IReadOnlyList<double> EffectiveProbabilities { get; init; }
        public double? StreakProbability { get; init; }
        public double? SoftcapRetention { get; init; }
        public string PolicyVersion => "r3-pa-preview/1";
        public bool SettlementAllowed => false;
    }

    public static class PaPolicy
    {
        private static readonly int[] NoGrowth = { 100 };
        private static readonly Dictionary<Grade, (int MaxPa, int[] Weights)[]> Tables = new()
        {
            [Grade.B] = new[] {
                (99, new[] {25,55,15,5}), (119, new[] {30,55,10,5}),
                (129, new[] {40,52,6,2}) },
            [Grade.A] = new[] {
                (99, new[] {5,10,15,30,30,10}), (119, new[] {7,12,20,24,28,9}),
                (129, new[] {10,15,25,20,25,5}), (139, new[] {15,20,25,30,10}),
                (149, new[] {25,25,30,15,5}) },
            [Grade.S] = new[] {
                (99, new[] {1,2,5,14,44,34}), (119, new[] {2,3,7,19,39,30}),
                (129, new[] {3,5,12,25,29,26}), (139, new[] {5,10,20,25,25,15}),
                (149, new[] {10,15,20,30,20,5}), (159, new[] {20,25,20,25,10}),
                (164, new[] {30,30,30,10}) },
            [Grade.SPlus] = new[] {
                (99, new[] {0,0,0,5,25,45,15,10}), (119, new[] {0,0,2,10,25,38,19,6}),
                (129, new[] {0,2,5,13,25,35,15,5}), (139, new[] {2,3,10,20,25,30,8,2}),
                (149, new[] {5,5,15,20,25,20,10}), (159, new[] {5,10,20,25,25,15}),
                (169, new[] {10,15,20,30,20,5}), (179, new[] {25,25,30,15,5}),
                (189, new[] {60,32,6,2}), (199, new[] {91,8,1}) }
        };

        public static IReadOnlyList<int> Probabilities(Grade grade, int pa)
        {
            if (!Enum.IsDefined(grade) || pa is < 1 or > 200) throw new ArgumentOutOfRangeException();
            if (Tables.TryGetValue(grade, out var rows))
                foreach (var row in rows)
                    if (pa <= row.MaxPa) return Array.AsReadOnly(row.Weights);
            return Array.AsReadOnly(NoGrowth);
        }

        public static double Softcap(int growth) => growth switch
        {
            < 0 => throw new ArgumentOutOfRangeException(nameof(growth)),
            < 10 => 1, < 15 => .9, < 20 => .6, < 25 => .25, < 30 => .05, < 35 => .01, _ => .001
        };

        private static double StreakChance(PaScenario input)
        {
            if (input.Grade < Grade.A) return 0;
            double[] a = { 0, 0, .10, .20, .35, .50, .60 };
            double[] s = { 0, 0, .25, .45, .65, .80, .90 };
            double factor = input.Pa switch
            {
                <= 139 => 1, <= 159 => .75, <= 169 => .5, <= 179 => .25, <= 189 => .05, <= 199 => .005, _ => 0
            };
            return Math.Max(a[Math.Min(6, input.AStreak)], s[Math.Min(6, input.SStreak)]) * factor;
        }

        private static int Increase(PaScenario input, int drawn, bool streak)
        {
            int cap = input.Grade switch { Grade.B => 130, Grade.A => 150, Grade.S => 165, Grade.SPlus => 200, _ => input.Pa };
            int basic = Math.Min(drawn, Math.Max(0, cap - input.Pa));
            int streakCap = input.AdultTopTier && input.TopTierGradeStreak >= 3 &&
                input.Grade is Grade.A or Grade.S ? cap + 5 : cap;
            int bonus = streak && input.Pa + basic < streakCap ? 1 : 0;
            int annual = input.Grade == Grade.SPlus ? 7 : input.Grade == Grade.B ? 3 : 5;
            return Math.Min(Math.Min(basic + bonus, annual), 200 - input.Pa);
        }

        public static PaPreview Preview(PaScenario input, bool combinedDraftScenario = false)
        {
            int before = input?.Pa ?? 0;
            if (input == null || !Enum.IsDefined(input.Grade) || input.Ca < 1 || input.Ca > input.Pa ||
                input.Pa > 200 || input.Player == null || input.Player.Uid == 0 || input.Player.BirthDate.Year < 1850 ||
                string.IsNullOrWhiteSpace(input.Career) || string.IsNullOrWhiteSpace(input.AnnualSlot) ||
                input.AttributedGrowth < 0 || input.AStreak < 0 || input.SStreak < 0 ||
                input.TopTierGradeStreak < 0 || input.SStreak > input.AStreak ||
                input.TopTierGradeStreak > (input.Grade == Grade.S ? input.SStreak : input.AStreak))
                return new("invalid_pa_input", before, null, null, null, null, null, null);
            if (!input.EligibleCandidate || input.Grade == Grade.SPlus && !(input.AdultTopTier && input.WorldProof))
                return new("eligibility_deferred", before, null, null, null, null, null, null);
            if (input.Grade < Grade.B)
                return new PaPreview("hold_preview", before, before, 0, 0, null, null, null)
                { BaseProbabilitiesPercent = Probabilities(input.Grade, before), EffectiveProbabilities = new[] { 1d },
                    StreakProbability = 0, SoftcapRetention = 1 };

            var weights = Probabilities(input.Grade, before);
            double expectation = weights.Select((weight, gain) => weight * gain / 100d).Sum();
            double streakChance = combinedDraftScenario ? StreakChance(input) : 0;
            double keep = combinedDraftScenario ? Softcap(input.AttributedGrowth) : 1;
            var distribution = new double[8];
            for (int gain = 0; gain < weights.Count; gain++)
            {
                double probability = weights[gain] / 100d;
                distribution[Increase(input, gain, false)] += probability * (1 - streakChance) * keep;
                distribution[Increase(input, gain, true)] += probability * streakChance * keep;
            }
            distribution[0] += 1 - keep;
            double effective = distribution.Select((probability, gain) => probability * gain).Sum();
            double roll = Draw(input, "base");
            double? streak = combinedDraftScenario ? Draw(input, "streak") : null;
            double? softcap = combinedDraftScenario ? Draw(input, "softcap") : null;
            int delta = Increase(input, Select(weights, roll), streak.HasValue && streak.Value < streakChance);
            if (softcap.HasValue && softcap.Value >= keep) delta = 0;
            return new PaPreview(combinedDraftScenario ? "combined_draft_preview" : "base_only_preview", before, before + delta,
                expectation, effective, roll, streak, softcap)
            {
                BaseProbabilitiesPercent = weights, EffectiveProbabilities = distribution,
                StreakProbability = streakChance, SoftcapRetention = keep
            };
        }

        private static int Select(IReadOnlyList<int> weights, double roll)
        {
            int sum = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                sum += weights[i];
                if (roll * 100 < sum) return i;
            }
            throw new InvalidOperationException("invalid_probability_table");
        }

        private static double Draw(PaScenario scenario, string stream)
        {
            using var payload = new MemoryStream();
            using (var writer = new BinaryWriter(payload, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write("potentialproject.rng/1");
                writer.Write(scenario.Career);
                writer.Write(scenario.Player.Uid);
                writer.Write(scenario.Player.BirthDate.DayNumber);
                writer.Write(scenario.AnnualSlot);
                writer.Write(stream);
            }
            var digest = SHA256.HashData(payload.ToArray());
            ulong bits = System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(digest);
            return (bits >> 11) * (1d / (1UL << 53));
        }
    }
}
