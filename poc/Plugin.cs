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
        private ProbeController controller;

        public override void Load()
        {
            var directory = Environment.GetEnvironmentVariable("POTENTIAL_PROJECT_G1");
            if (string.IsNullOrWhiteSpace(directory)) return;
            try
            {
                BuildGuard.VerifyBuild(Paths.GameRootPath);
                var run = RunSpec.Load(directory);
                controller = new ProbeController(run, Log);
                AddComponent<ProbeBehaviour>().Attach(controller);
                Log.LogInfo("G1 MatchIdentity observer configured. Await match UI readiness before Ctrl+Shift+F7.");
            }
            catch (Exception ex)
            {
                controller?.Dispose();
                controller = null;
                Log.LogError("G1 startup blocked: " + ex.GetType().Name);
            }
        }
        public override bool Unload()
        {
            controller?.Dispose();
            controller = null;
            return true;
        }
    }

    public sealed class RunSpec
    {
        public string Track { get; set; }
        public string GameDate { get; set; }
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
            var json = File.ReadAllText(Path.Combine(path, "g1-run.json"));
            using (var document = JsonDocument.Parse(json))
            {
                var names = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                foreach (var property in document.RootElement.EnumerateObject())
                    if ((property.Name != "Track" && property.Name != "GameDate") || !names.Add(property.Name))
                        throw new InvalidOperationException("unexpected_match_identity_setting");
            }
            var result = JsonSerializer.Deserialize<RunSpec>(json);
            if (result == null || !MatchIdentity.Allows(result.Track, result.GameDate))
                throw new InvalidOperationException("match_identity_track_and_date_required");
            string diagnostic = Path.Combine(path, "diagnostic-only");
            System.IO.Directory.CreateDirectory(diagnostic);
            CheckDirectory(diagnostic);
            result.Directory = diagnostic;
            return result;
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
