using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace PotentialProject.G1
{
    internal sealed class Sample
    {
        public double? Value { get; set; }
        public string Status { get; set; }
        public string Source { get; set; }
        public string Unit { get; set; }
        public string Stage { get; set; }

        public static Sample Read(double? value, string source, string unit, bool candidate)
        {
            string status = !value.HasValue ? "unavailable" :
                double.IsNaN(value.Value) || double.IsInfinity(value.Value) ? "unverified_mapping" :
                candidate || (value.Value < 0 && unit != "xgp") ? "unverified_mapping" :
                value.Value == 0 ? "actual_zero" : "observed";
            return new Sample
            {
                Value = value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value) ? value : null,
                Source = source, Unit = unit, Status = status
            };
        }
    }

    internal sealed class StatsRow
    {
        public string Source { get; set; }
        public string Status { get; set; }
        public int Index { get; set; }
        public string Scope { get; set; }
        public string SeasonIdentityStatus { get; set; } = "unverified_mapping";
        public string LeagueLoadState { get; set; } = "unknown";
        public string MatchDetail { get; set; } = "unknown";
        public Dictionary<string, Sample> Fields { get; } = new Dictionary<string, Sample>();
    }

    internal sealed class PlayerResult
    {
        public string Target { get; set; }
        public int? RequestedUid { get; set; }
        public int? ReturnedUid { get; set; }
        public double? TeamId { get; set; }
        public double? ClubId { get; set; }
        public string DateOfBirth { get; set; }
        public string Status { get; set; }
        public string Reason { get; set; }
        public double ElapsedMs { get; set; }
        public int BindingReads { get; set; }
        public bool StopBatch { get; set; }
        public List<StatsRow> Rows { get; } = new List<StatsRow>();
        public Dictionary<string, string> StageStatuses { get; } = new Dictionary<string, string>();
    }

    internal interface IPlayerSource
    {
        PlayerResult Read(int uid);
    }

    internal static class Collector
    {
        public static string CheckpointDate(string value)
        {
            // Only year-first dates and timestamps. Do not guess the order of date components.
            string[] formats = { "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss",
                "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK" };
            if (!DateTime.TryParseExact(value, formats, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var date) || date.Year < 1900 || date.Year >= 2200)
                return null;
            return value.Substring(0, 10);
        }

        public static readonly string[] Names =
            { "Chigwada", "Odegaard", "Porter", "Martinelli", "Hauge" };

        public static int?[] Targets(int? odegaard, int? martinelli, int? hauge)
        {
            var uids = new int?[] { 2000386941, odegaard, 2000407543, martinelli, hauge };
            var present = uids.Where(uid => uid.HasValue).ToArray();
            if (present.Any(uid => uid <= 0) || present.Distinct().Count() != present.Length)
                throw new ArgumentException("Target UIDs must be positive and distinct.");
            return uids;
        }

        public static PlayerResult Collect(IPlayerSource source, int index, int? uid)
        {
            var timer = Stopwatch.StartNew();
            var result = new PlayerResult { Status = "uid_unconfirmed" };
            if (uid.HasValue)
            {
                try
                {
                    result = source.Read(uid.Value);
                    if (result.ReturnedUid.HasValue && result.ReturnedUid != uid)
                    {
                        result.Rows.Clear();
                        result.Status = "uid_mismatch";
                        result.StopBatch = true;
                    }
                }
                catch (TimeoutException)
                {
                    result.Status = "timeout";
                    result.StopBatch = true;
                }
                catch (Exception ex)
                {
                    result.Status = "query_failed";
                    result.Reason = ex.GetType().Name;
                    result.StopBatch = true;
                }
            }
            result.Target = Names[index];
            result.RequestedUid = uid;
            result.ElapsedMs = timer.Elapsed.TotalMilliseconds;
            return result;
        }

        public static double? Percentile(IEnumerable<double> samples, double fraction)
        {
            var ordered = samples.OrderBy(value => value).ToArray();
            if (ordered.Length == 0) return null;
            return ordered[(int)Math.Ceiling(ordered.Length * fraction) - 1];
        }
    }
}
