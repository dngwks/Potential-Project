using System;
using System.Collections.Generic;
using System.IO;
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

        public static EvaluationInput Read(Stream source)
        {
            var result = JsonSerializer.Deserialize<EvaluationInput>(source);
            if (!CanPreview(result)) throw new InvalidDataException("unsupported_evaluation_input");
            return result;
        }

        public static bool CanPreview(EvaluationInput input) => input?.Schema == Schema &&
            (input.Usage == "synthetic_preview" && input.SourceStatus == "synthetic" ||
             input.Usage == "evaluation_input" && input.SourceStatus == "source_verified");

        // A producer's labels are necessary for transport, and do not grant settlement authority.
        // R3 draft policy and the future branch/ledger verifier keep this assembly preview-only.
        public static bool CanSettle(EvaluationInput input) => false;
    }
}
