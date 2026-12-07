using System;

namespace PotentialProject.G1
{
    internal static class MatchIdentity
    {
        public const string Track = "MatchIdentity";
        public const string Date = "2026-12-12";
        public const uint Uid = 2000289838;
        public const string BirthDate = "2007-04-04";
        public const uint HomeTeam = 605;
        public const uint AwayTeam = 689;
        public const int MaxPlayers = 128;
        public const int MaxMs = 250;
        public const int MaxFrames = 6;
        public const int BatchMs = 15000;

        public static bool Allows(string track, string date) => track == Track && date == Date;
        public static bool AllowsPhase(bool kickedOff, bool paused, int? clockMinute) =>
            !kickedOff || paused && clockMinute == 0;
        public static bool FixtureMatches(string date, uint? home, uint? away) =>
            date == Date && home == HomeTeam && away == AwayTeam;
        public static bool WaitAllowed(int frames, long ms) => frames < MaxFrames && ms < MaxMs;

        public static string FixtureStatus(string date, uint? home, uint? away) =>
            date == null ? "fixture_date_unavailable" : date != Date ? "fixture_date_mismatch" :
            home == null || away == null ? "fixture_teams_unavailable" :
            FixtureMatches(date, home, away) ? "fixture_verified" : "fixture_teams_mismatch";

        public static bool PersistentIdentityContinues(string initial, string current) =>
            string.IsNullOrWhiteSpace(initial) || string.IsNullOrWhiteSpace(current) || initial == current;

        public static string FinalOutcome(string first, string continuity, bool cleanupFailed, bool traceIncomplete)
        {
            if (cleanupFailed) return "cleanup_failed";
            if (first != "match_identity_verified") return first;
            if (continuity != "continued") return continuity == "changed"
                ? "match_context_invalidated" : "match_context_unverified_at_publication";
            return traceIncomplete ? "match_trace_incomplete" : first;
        }

        public static string Verify(uint? uid, string birthDate) =>
            uid == null ? "uid_unresolved" : uid != Uid ? "uid_mismatch" :
            birthDate == null ? "birth_date_unresolved" :
            birthDate != BirthDate ? "birth_date_mismatch" : "match_identity_verified";
    }

    internal sealed class MatchIdentityResult
    {
        public string Context => "match_ui_assisted";
        public uint ExpectedUid => MatchIdentity.Uid;
        public string ExpectedBirthDate => MatchIdentity.BirthDate;
        public string Phase { get; set; }
        public int CandidatesRead { get; set; }
        public int NonTargetUids { get; set; }
        public uint? HomeTeam { get; set; }
        public uint? AwayTeam { get; set; }
        public string FixturePublication { get; set; }
        public string FixtureDate { get; set; }
        public string FixtureDateStatus { get; set; }
        public string FixtureDateDeclaredType { get; set; }
        public string FixtureStatus { get; set; }
        public string PersistentIdentityStatus { get; set; }
        public string WorldDateStatus { get; set; }
        public string FirstStopReason { get; set; }
        public string FinalContinuity { get; set; }
        public string CleanupStatus { get; set; }
        public int CaptureCount { get; set; }
        public string HookStatus { get; set; }
        public bool HookCleanupCompleted { get; set; }
        public int? RosterCount { get; set; }
        public string ReferenceStatus { get; set; }
        public string ReferenceType { get; set; }
        public string Publication { get; set; }
        public ScalarRead UidRead { get; set; }
        public uint? ReturnedUid { get; set; }
        public string BirthDate { get; set; }
        public string BirthDateStatus { get; set; }
        public string BirthDateDeclaredType { get; set; }
        public string BirthDateWrapperType { get; set; }
        public string BirthDatePayloadType { get; set; }
    }

    internal sealed class MatchCapturePolicy
    {
        public int CaptureCount { get; private set; }
        public bool Invalidated { get; private set; }
        public void Capture(bool sameSession)
        {
            if (CaptureCount != 0 && !sameSession) Invalidated = true;
            CaptureCount++;
        }
        public void Invalidate() => Invalidated = true;
        public bool Available => CaptureCount > 0 && !Invalidated;
    }
}
