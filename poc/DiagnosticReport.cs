using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PotentialProject.G1
{
    internal sealed class ProbeObservation
    {
        public string Mode { get; set; }
        public string Experiment { get; set; }
        public string ReferenceSource { get; set; }
        public string ReferenceContext { get; set; }
        public string ContextEvidence => "operator_declared_candidate";
        public int Calls { get; set; }
        public int WaitFrames { get; set; }
        public double MaxStepMs { get; set; }
        public double MaxFieldReadMs { get; set; }
        public PlayerResult Result { get; set; }
    }

    internal sealed class DiagnosticReport
    {
        public string Schema => "potentialproject.g1.diagnostic/4";
        public string Usage => "diagnostic_only";
        public string SourceStatus => "source_unverified";
        public string ContinuityCoverage => "observed_world_transitions_only";
        public string SteamBuild => "26797085";
        public string Track { get; set; }
        public string EvidenceGrade { get; set; }
        public string Outcome { get; set; }
        public string ExpectedGameDate { get; set; }
        public string ObservedGameDate { get; set; }
        public string DateCreatedAuxiliary { get; set; }
        public long? BatchGeneration { get; set; }
        public long FinalGeneration { get; set; }
        public int DroppedObservations { get; set; }
        public List<string> LoadCandidates { get; } = new List<string>();
        public List<ProbeObservation> Probes { get; } = new List<ProbeObservation>();
        public Dictionary<string, string> Experiments { get; } = new Dictionary<string, string>();
        public List<ScalarControlResult> ScalarControls { get; } = new List<ScalarControlResult>();
        public MatchIdentityResult MatchIdentity { get; set; }
        public BindingEvent[] BindingEvents { get; set; }
        public int DroppedBindingEvents { get; set; }
        public bool BindingCleanupFailed { get; set; }
        public List<double> FrameMs { get; } = new List<double>();
        public double BatchMs { get; set; }
        public double ObserverMaxMs { get; set; }
        public long PeakWorkingSetBytes { get; set; }
        public double? P50Ms => Collector.Percentile(Probes.Select(p => p.Result.ElapsedMs), .50);
        public double? P95Ms => Collector.Percentile(Probes.Select(p => p.Result.ElapsedMs), .95);
        public IEnumerable<object> ModeTimings => Probes.GroupBy(p => new { p.Mode, p.Experiment }).Select(group => new
        {
            group.Key.Mode, group.Key.Experiment, Count = group.Count(),
            P50Ms = Collector.Percentile(group.Select(p => p.Result.ElapsedMs), .50),
            P95Ms = Collector.Percentile(group.Select(p => p.Result.ElapsedMs), .95)
        });

        public string Write(string diagnosticDirectory)
        {
            string name = "g1-diagnostic-" + Guid.NewGuid().ToString("N") + ".json";
            string path = Path.Combine(diagnosticDirectory, name);
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, this);
            File.Move(temporary, path);
            return name;
        }
    }

    // Contract for future consumers. The PoC has no evaluator or settlement writer.
    internal static class EvaluationInputBoundary
    {
        public static bool Allows(string schema, string usage, string sourceStatus) =>
            schema == "potentialproject.evaluation/1" && usage == "evaluation_input" &&
            sourceStatus == "source_verified";
    }
}
