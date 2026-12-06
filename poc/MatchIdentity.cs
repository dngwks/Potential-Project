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
