using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace PotentialProject.Core
{
    public enum Position { GK, CB, FB_WB, DM, CM, AMC, WG, ST }
    public enum Grade { E, D, C, B, A, S, SPlus }
    public enum MetricUnit { Total, Ratio, Rating }
    public sealed record PlayerKey(uint Uid, DateOnly BirthDate);
    public sealed record SeasonScope(string Competition, string Season, string RegularStages);
    public sealed record Evidence(string ProviderVersion, string ArtifactSha256, string FieldMapVersion,
        bool IdentityVerified, bool RegularScopeVerified, bool MinutesVerified, bool MembershipVerified,
        bool SingleActualPositionVerified);
    public sealed record Metric(MetricUnit Unit, double Numerator, int? Denominator, bool Verified);
    public sealed record SeasonPlayer(PlayerKey Player, SeasonScope Scope, Position Position, int Minutes,
        int AvailableMinutes, bool SameLeagueAfterWindow, int AgeAtWindow, Evidence Evidence,
        Dictionary<string, Metric> Metrics);
    public sealed record EvaluationInput(string Schema, string Usage, string SourceStatus, SeasonScope Scope,
        bool EndedAdultRegularSeason, bool CohortComplete, SeasonPlayer Target, List<SeasonPlayer> Cohort);

    public static class EvaluationContract
    {
        public const string Schema = "potentialproject.evaluation/1";

        // This review assembly has no independently approved real-input hashes.
        // Additions require independent G1-C/G2 evidence and explicit review.
        private static readonly HashSet<string> ReviewedRealInputHashes = new(StringComparer.OrdinalIgnoreCase);
        private static string Fingerprint(EvaluationInput input) =>
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));

        private static void RejectDuplicateProperties(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in value.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new InvalidDataException("duplicate_json_property");
                    RejectDuplicateProperties(property.Value);
                }
            }
            else if (value.ValueKind == JsonValueKind.Array)
                foreach (var item in value.EnumerateArray()) RejectDuplicateProperties(item);
        }

        public static EvaluationInput Read(Stream source)
        {
            using var document = JsonDocument.Parse(source);
            RejectDuplicateProperties(document.RootElement);
            var result = document.RootElement.Deserialize<EvaluationInput>();
            if (!CanPreview(result)) throw new InvalidDataException("unsupported_evaluation_input");
            return result;
        }

        public static bool CanPreview(EvaluationInput input) => input?.Schema == Schema &&
            (input.Usage == "synthetic_preview" && input.SourceStatus == "synthetic" ||
             input.Usage == "evaluation_input" && input.SourceStatus == "source_verified" &&
               ReviewedRealInputHashes.Count > 0 && ReviewedRealInputHashes.Contains(Fingerprint(input)));

        // A producer's labels are necessary for transport, and do not grant settlement authority.
        // R3 draft policy and the future branch/ledger verifier keep this assembly preview-only.
        public static bool CanSettle(EvaluationInput input) => false;
    }
}
