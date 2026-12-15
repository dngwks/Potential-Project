using System.Collections.Generic;

namespace PotentialProject.G1
{
    internal static class PlayerIdentityProbe
    {
        public static IEnumerable<int> Read(PlayerProbe probe, int uid)
        {
            FieldRead id = null;
            foreach (int step in probe.Read("person.UniqueId", FieldKind.Id, v => id = v)) yield return step;
            probe.Result.StageStatuses["uid"] = id.Status;
            if (!(id.Value is long returned) || returned != uid)
            {
                probe.Result.ReturnedUid = id.Value is long wrong ? (int?)wrong : null;
                probe.Result.Status = id.Value == null ? "uid_unresolved" : "uid_mismatch";
                if (id.Value != null) probe.StopBatch = true;
                yield break;
            }
            probe.Result.ReturnedUid = (int)returned;
            probe.Result.StageStatuses["uid"] = "uid_resolved";
            foreach (int step in probe.Read("person.Team.UniqueId", FieldKind.Id, v =>
            {
                probe.Result.TeamId = v.Value is long value ? (double?)value : null;
                probe.Result.StageStatuses["team"] = v.Status;
            })) yield return step;
            foreach (int step in probe.Read("person.Team.Club.UniqueId", FieldKind.Id, v =>
            {
                probe.Result.ClubId = v.Value is long value ? (double?)value : null;
                probe.Result.StageStatuses["club"] = v.Status;
            })) yield return step;
            foreach (int step in probe.Read("person.DateOfBirth", FieldKind.Date, v =>
            {
                probe.Result.DateOfBirth = v.Value as string;
                probe.Result.StageStatuses["date_of_birth"] = v.Status;
            })) yield return step;

            probe.Result.Status = "identity_observed";
        }
    }
}
