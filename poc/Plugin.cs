using System;
using System.IO;
using System.Text.Json;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace PotentialProject.G1
{
    [BepInPlugin("potentialproject.g1", "Potential Project G1", "0.1.0")]
    public sealed class Plugin : BasePlugin
    {
        public override void Load()
        {
            var directory = Environment.GetEnvironmentVariable("POTENTIAL_PROJECT_G1");
            if (string.IsNullOrWhiteSpace(directory)) return;
            try
            {
                BuildGuard.VerifyBuild(Paths.GameRootPath);
                var run = RunSpec.Load(directory);
                AddComponent<ProbeBehaviour>().Attach(new ProbeController(run, Log));
                Log.LogInfo("G1 A/B observer configured. Ctrl+Shift+F7 requests one diagnostic report.");
            }
            catch (Exception ex)
            {
                Log.LogError("G1 startup blocked: " + ex.GetType().Name);
            }
        }
    }

    public sealed class RunSpec
    {
        public string Track { get; set; }
        public string GameDate { get; set; }
        public string Mode { get; set; }
        public string RosterPath { get; set; }
        public string ReferenceContext { get; set; }
        public ExpectedPlayerIdentity Target { get; set; }
        public bool AlternateControlApproved { get; set; }
        public StatsSelection Selection { get; set; }
        internal string Directory { get; private set; }

        internal static RunSpec Load(string path)
        {
            if (!Path.IsPathFullyQualified(path))
                throw new InvalidOperationException("absolute_output_directory_required");
            path = Path.GetFullPath(path);
            string game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Paths.GameRootPath));
            if (path.Equals(game, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(game + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("output_inside_game");
            CheckDirectory(path);
            var result = JsonSerializer.Deserialize<RunSpec>(File.ReadAllText(Path.Combine(path, "g1-run.json")));
            if (result == null || (result.Track != "A" && result.Track != "B") ||
                (result.Track == "B" && !result.HasApprovedProbe()) ||
                !DateTime.TryParseExact(result.GameDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _))
                throw new InvalidOperationException("track_mode_and_date_required");
            string diagnostic = Path.Combine(path, "diagnostic-only");
            System.IO.Directory.CreateDirectory(diagnostic);
            CheckDirectory(diagnostic);
            result.Directory = diagnostic;
            return result;
        }

        private bool HasApprovedProbe()
        {
            bool worldPath = RosterPath == "game.GameCurrentManager.Team.Players";
            bool screenPath = RosterPath == "team.Players" || RosterPath == "team.SquadPlayers" ||
                RosterPath == "match.MatchHumanTeam.SquadPlayers" ||
                RosterPath == "match.HomeTeam.Players" || RosterPath == "match.AwayTeam.Players";
            return (Mode == "Immediate" || Mode == "Wait") &&
                ((ReferenceContext == "world_available" && worldPath) ||
                ((ReferenceContext == "screen_assisted" || ReferenceContext == "profile_assisted") && screenPath)) &&
                Target != null && Target.Uid > 0 &&
                (Target.Uid == 2000386941 || Target.Uid == 2000407543 || AlternateControlApproved) &&
                (!Target.ClubId.HasValue || Target.ClubId > 0) &&
                (Target.BirthDate == null || Collector.CheckpointDate(Target.BirthDate) == Target.BirthDate) &&
                Target.HasIndependentEvidence && (Selection == null || Selection.IsValid);
        }

        internal static void CheckDirectory(string path)
        {
            for (var parent = new DirectoryInfo(path); parent != null; parent = parent.Parent)
            {
                if (!parent.Exists || (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("output_directory_missing_or_redirected");
            }
        }
    }

    public sealed class ProbeBehaviour : MonoBehaviour
    {
        private ProbeController controller;

        public ProbeBehaviour(IntPtr pointer) : base(pointer) { }

        // Called from Plugin.Load in CLR. The injector also inspects non-public methods.
        [HideFromIl2Cpp]
        internal void Attach(ProbeController value) => controller = value;

        public void Update() => controller?.Update();

        public void OnDestroy()
        {
            var current = controller;
            controller = null;
            current?.Dispose();
        }
    }
}
