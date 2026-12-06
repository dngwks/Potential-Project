using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using PotentialProject.G1;

internal static class Tests
{
    private sealed class Source : IPlayerSource
    {
        public Func<int, PlayerResult> Query;
        public PlayerResult Read(int uid) => Query(uid);
    }

    private static int passed;

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        passed++;
        Console.WriteLine("PASS " + name);
    }

    public static void Run()
    {
        var targets = Collector.Targets(null, null, null);
        var source = new Source { Query = uid => throw new InvalidOperationException("unexpected call") };
        Check(targets.Length == 5 && targets[0] == 2000386941 && targets[2] == 2000407543, "known UID fixture");
        Check(Collector.Collect(source, 1, null).Status == "uid_unconfirmed", "unknown UID never queried");
        bool rejected = false;
        try { Collector.Targets(2000386941, 2, 3); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "duplicate UID rejected");
        rejected = false;
        try { Collector.Targets(0, 2, 3); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "invalid UID rejected");

        source.Query = uid => new PlayerResult
        {
            ReturnedUid = uid + 1, Rows = { new StatsRow { Status = "observed_row" } }
        };
        var outcome = Collector.Collect(source, 0, targets[0]);
        Check(outcome.Status == "uid_mismatch" && outcome.StopBatch && outcome.Rows.Count == 0,
            "mismatched identity clears rows and stops batch");
        source.Query = uid => throw new TimeoutException();
        outcome = Collector.Collect(source, 0, targets[0]);
        Check(outcome.Status == "timeout" && outcome.StopBatch, "timeout stops batch");
        source.Query = uid => throw new IOException();
        Check(Collector.Collect(source, 0, targets[0]).Reason == "IOException", "query exception recorded");

        Check(Sample.Read(0, "Appearances", "matches", false).Status == "actual_zero", "observed zero");
        var missing = Sample.Read(null, "MinutesPlayed", "minutes", true);
        Check(missing.Status == "unavailable" && missing.Value == null, "missing minutes remain null");
        Check(Sample.Read(2550, "MinutesPlayed", "minutes", true).Status == "unverified_mapping", "candidate minutes remain unverified");
        Check(Sample.Read(-1, "MinutesPlayed", "minutes", false).Status == "unverified_mapping", "negative minutes sentinel");
        Check(Sample.Read(-6.78, "ExpectedGoalsPrevented", "xgp", true).Value == -6.78, "signed xGP candidate preserved");
        Check(Sample.Read(double.NaN, "MinutesPlayed", "minutes", true).Value == null, "NaN rejected");
        Check(Sample.Read(double.PositiveInfinity, "MinutesPlayed", "minutes", true).Value == null, "infinity rejected");
        Check(Collector.Percentile(new[] { 5d, 1d, 4d, 2d, 3d }, .50) == 3d, "P50 nearest rank");
        Check(Collector.Percentile(new[] { 5d, 1d, 4d, 2d, 3d }, .95) == 5d, "P95 nearest rank");
        Check(Collector.Percentile(Array.Empty<double>(), .95) == null, "empty timings");
        Check(Collector.CheckpointDate("2026-07-13T15:33:40Z") == "2026-07-13", "checkpoint ISO timestamp");
        Check(Collector.CheckpointDate("2026-07-13 15:33:40") == "2026-07-13", "checkpoint year-first date and time");
        Check(Collector.CheckpointDate("07/08/26") == null && Collector.CheckpointDate(null) == null,
            "ambiguous or missing checkpoint date rejected");

        source.Query = uid => new PlayerResult
        {
            ReturnedUid = uid, Status = "uid_resolved",
            Rows =
            {
                new StatsRow { Scope = "competition_candidate", Fields =
                    { ["appearances"] = Sample.Read(0, "Appearances", "matches", false) } },
                new StatsRow { Scope = "career_league_category", Fields =
                    { ["appearances"] = Sample.Read(29, "Appearances", "matches", false) } }
            }
        };
        outcome = Collector.Collect(source, 3, 42);
        using (var doc = JsonDocument.Parse(JsonSerializer.Serialize(outcome)))
        {
            var rows = doc.RootElement.GetProperty("Rows");
            Check(rows.GetArrayLength() == 2 &&
                rows[0].GetProperty("Fields").GetProperty("appearances").GetProperty("Value").GetDouble() == 0 &&
                rows[1].GetProperty("Fields").GetProperty("appearances").GetProperty("Value").GetDouble() == 29,
                "Martinelli synthetic current zero and history stay separate through JSON serialization");
        }
        DiagnosticTests.Run(Check);
        Console.WriteLine(passed + " offline checks passed.");
    }
}
