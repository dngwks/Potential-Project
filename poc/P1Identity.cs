using System;
using System.Collections.Generic;

namespace PotentialProject.G1
{
    internal sealed class P1Stage
    {
        public string Path { get; set; }
        public string Status { get; set; }
        public string Publication { get; set; }
        public string ReferenceDeclaredType { get; set; }
        public string ReferenceWrapperType { get; set; }
        public string ReferencePayloadType { get; set; }
        public ScalarRead UidRead { get; set; }
        public uint? ReturnedUid { get; set; }
        public string BirthDate { get; set; }
        public string BirthDateStatus { get; set; }
        public string BirthDateDeclaredType { get; set; }
        public string BirthDateWrapperType { get; set; }
        public string BirthDatePayloadType { get; set; }
        public int WaitFrames { get; set; }
        public double ElapsedMs { get; set; }
    }

    internal sealed class P1Result
    {
        public string ReferenceContext => "screen_assisted";
        public string RosterPath => P1Identity.RosterPath;
        public uint ExpectedUid => P1Identity.Uid;
        public string ExpectedBirthDate => P1Identity.BirthDate;
        public string Mode => "Wait";
        public int? RosterCount { get; set; }
        public string RosterStatus { get; set; }
        public Dictionary<string, int> ScanStatuses { get; } = new Dictionary<string, int>();
        public P1Stage Original { get; } = new P1Stage { Status = "not_run" };
        public P1Stage Transferred { get; } = new P1Stage { Status = "not_run" };
        public P1Stage Constructed { get; } = new P1Stage { Status = "not_run" };
    }

    internal static class P1Identity
    {
        public const uint Uid = 2000386941;
        public const string BirthDate = "2007-10-15";
        public const string RosterPath = "team.Players";
        public const int WaitFrames = 6;
        public const int WaitMs = 250;
        public const int TotalMs = 15000;

        public static bool Allows(string track, string date) => track == "P1" && date == "2027-06-21";
        public static bool MayWait(int waited, long ms) => waited < WaitFrames && ms < WaitMs;
        public static bool Pending(string state) => state == "managed_null" || state == "typed_null";

        public static string UidStatus(P1Stage stage)
        {
            if (stage.UidRead.Status != "decoded") return stage.UidRead.Status;
            if (!stage.UidRead.Number.TryUid(out uint uid)) return "uid_out_of_range_or_not_integer";
            stage.ReturnedUid = uid;
            return uid == Uid ? "uid_match" : "uid_mismatch";
        }

        public static bool MayAdvance(P1Stage stage, bool contextCurrent, bool cleanupFailed) =>
            stage.Status == "identity_verified" && contextCurrent && !cleanupFailed;

        public static string ComparisonOutcome(P1Stage stage)
        {
            if (stage.Status == "identity_verified") return "p1_identity_verified_both";
            if (stage.Status == "uid_mismatch" || stage.Status == "birth_date_mismatch")
                return "p1_constructed_identity_mismatch";
            return "p1_fm_reference_verified_comparison_unverified";
        }

        public static string Verify(P1Stage stage)
        {
            if (!stage.ReturnedUid.HasValue) return "uid_unresolved";
            if (stage.ReturnedUid != Uid) return "uid_mismatch";
            if (stage.BirthDate == null) return "birth_date_unresolved";
            return stage.BirthDate == BirthDate ? "identity_verified" : "birth_date_mismatch";
        }
    }
}
