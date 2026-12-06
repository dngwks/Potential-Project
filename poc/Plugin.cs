using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using FM.UI;
using UnityEngine;
using UnityEngine.InputSystem;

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
                var run = RunSpec.Load(directory);
                VerifyBuild();
                var behaviour = AddComponent<ProbeBehaviour>();
                behaviour.Configure(run, Log);
                Log.LogInfo("G1 ready. Ctrl+Shift+F7 runs one read-only batch.");
            }
            catch (Exception ex)
            {
                Log.LogError("G1 startup blocked: " + ex.Message);
            }
        }

        private static void VerifyBuild()
        {
            string root = Paths.GameRootPath;
            var manifest = File.ReadAllText(Path.Combine(root, "..", "..", "appmanifest_4530370.acf"));
            if (!System.Text.RegularExpressions.Regex.IsMatch(manifest, "\"buildid\"\\s+\"26797085\""))
                throw new InvalidOperationException("unsupported_steam_build");

            Verify(root, "fm_Data/Plugins/x86_64/game_plugin.dll", "987DD99CFA1FF45911CA5ED156D2FE46CC0E475BE92EFBF674A5BA35FE38E804");
            Verify(root, "GameAssembly.dll", "8B5707A924A6C8CB493CD67BC620BE25A456AE5DC6B6F313F3F1D4F70FDEB552");
            Verify(root, "BepInEx/interop/FM.UI.dll", "7048BE21A1031BA5697D9289FB60FF5701F7EE0FAD845130B5EFF1426367FD6F");
            Verify(root, "BepInEx/interop/SI.Bindable.dll", "1897F3E197F2848BA064F3BF70F36C32000FF04CCAAD837972654EDF80FDCC51");
            Verify(root, "BepInEx/interop/SI.Core.dll", "7ADF83E9974DE9C7DBF4B6BEA6266006450CC820EF4D97D10A870AE074A8E9A2");
            Verify(root, "BepInEx/interop/SI.Interop.dll", "155B810646F285368BCDF9CE6C112B2CCA7913EF8F59D7DE9AA48A8F919FC1C0");
            Verify(root, "BepInEx/interop/FM.GamePlugin.dll", "B5E63DAB638DBE1F901E76C3E2D1C40E054673E91BDF5BE5C1A3F8D4B873FEBD");
            if (File.ReadAllText(Path.Combine(root, "BepInEx/interop/assembly-hash.txt")).Trim() !=
                "847d56bc0ac698901973d42a1fd35934")
                throw new InvalidOperationException("unsupported_interop_fingerprint");
        }

        private static void Verify(string root, string path, string expected)
        {
            using (var file = File.OpenRead(Path.Combine(root, path)))
            using (var sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                if (hash != expected) throw new InvalidOperationException("unsupported_hash:" + path);
            }
        }
    }

    public sealed class RunSpec
    {
        public string Career { get; set; }
        public string Branch { get; set; }
        public string GameDate { get; set; }
        public int? Odegaard { get; set; }
        public int? Martinelli { get; set; }
        public int? Hauge { get; set; }
        public bool Warm { get; set; }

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
            for (var parent = new DirectoryInfo(path); parent != null; parent = parent.Parent)
            {
                if (!parent.Exists || (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("output_directory_missing_or_redirected");
            }
            var result = JsonSerializer.Deserialize<RunSpec>(File.ReadAllText(Path.Combine(path, "g1-run.json")));
            if (result == null || string.IsNullOrWhiteSpace(result.Career) || string.IsNullOrWhiteSpace(result.Branch) ||
                !DateTime.TryParseExact(result.GameDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _))
                throw new InvalidOperationException("career_branch_and_date_required");
            Collector.Targets(result.Odegaard, result.Martinelli, result.Hauge);
            result.Directory = path;
            return result;
        }
    }

    public sealed class ProbeBehaviour : MonoBehaviour
    {
        private RunSpec run;
        private BepInEx.Logging.ManualLogSource log;
        private System.Collections.Generic.List<PlayerResult> results;
        private readonly System.Collections.Generic.List<double> frames = new System.Collections.Generic.List<double>();
        private Stopwatch total;
        private int?[] uids;
        private string dateCreated;
        private string observedGameDate;
        private string gameDateSource;
        private readonly System.Collections.Generic.Dictionary<string, string> dateDiagnostics =
            new System.Collections.Generic.Dictionary<string, string>();
        private string stopReason;
        private long peakWorkingSet;
        private int next;

        public ProbeBehaviour(IntPtr pointer) : base(pointer) { }

        internal void Configure(RunSpec spec, BepInEx.Logging.ManualLogSource logger)
        {
            run = spec;
            log = logger;
            uids = Collector.Targets(run.Odegaard, run.Martinelli, run.Hauge);
        }

        public void Update()
        {
            if (run == null) return;
            if (results == null)
            {
                var keyboard = Keyboard.current;
                if (keyboard == null || !keyboard.ctrlKey.isPressed || !keyboard.shiftKey.isPressed ||
                    !keyboard.f7Key.wasPressedThisFrame) return;
                results = new System.Collections.Generic.List<PlayerResult>();
                total = Stopwatch.StartNew();
            }
            else
            {
                frames.Add(Time.unscaledDeltaTime * 1000d);
            }

            if (next == uids.Length || stopReason != null)
            {
                Finish();
                return;
            }

            try
            {
                var manager = MultiplayerManager.Instance;
                if (manager == null || manager.GameState != GameState.GameWorld)
                    throw new InvalidOperationException("game_world_unavailable");
                // GameStateCache is a ScriptableObject. Its binding subsystem does not require a player panel.
                var caches = Resources.FindObjectsOfTypeAll<GameStateCache>();
                if (caches.Length != 1 || caches[0].m_bindings == null)
                    throw new InvalidOperationException("binding_subsystem_unavailable_or_ambiguous");
                var bindings = caches[0].m_bindings;
                using (var probe = new ProbeBindings(bindings))
                {
                    dateDiagnostics.Clear();
                    observedGameDate = null;
                    gameDateSource = null;
                    foreach (var path in new[] { "game.GameCurrentDate", "game.CurrentGameDate", "game.CurrentDate", "game.Date" })
                    {
                        var date = ReadContextDate(probe, path);
                        if (date == null) continue;
                        if (observedGameDate != null && observedGameDate != date)
                            throw new InvalidOperationException("game_date_bindings_disagree");
                        observedGameDate = date;
                        if (gameDateSource == null) gameDateSource = path;
                    }
                    var created = ReadCheckpointDate(probe);
                    if (observedGameDate == null) throw new InvalidOperationException("game_date_unavailable");
                    if (observedGameDate != run.GameDate) throw new InvalidOperationException("game_date_mismatch");
                    if (created == null) throw new InvalidOperationException("checkpoint_date_unavailable");
                    if (dateCreated != null && dateCreated != created)
                        throw new InvalidOperationException("checkpoint_date_changed");
                    dateCreated = created;
                }
                var result = Collector.Collect(new FmSource(bindings), next, uids[next]);
                results.Add(result);
                next++;
                if (result.StopBatch) stopReason = result.Status;
                using (var process = Process.GetCurrentProcess())
                    peakWorkingSet = Math.Max(peakWorkingSet, process.WorkingSet64);
            }
            catch (InvalidOperationException ex)
            {
                stopReason = ex.Message;
            }
            catch (Exception ex)
            {
                stopReason = "context_query_failed:" + ex.GetType().Name;
            }
        }

        private string ReadContextDate(ProbeBindings probe, string path)
        {
            try
            {
                var date = probe.Read(path, ProbeBindings.Date, true);
                dateDiagnostics[path] = date ?? "unavailable";
                return date;
            }
            catch (Exception ex)
            {
                dateDiagnostics[path] = "query_failed:" + ex.GetType().Name;
                return null;
            }
        }

        private string ReadCheckpointDate(ProbeBindings probe)
        {
            const string path = "game.DateCreated";
            string bindingType = null;
            try
            {
                var date = probe.Read(path, value =>
                {
                    bindingType = value.DataType?.FullName;
                    if (bindingType == "System.DateTime" && value.TryGet<Il2CppSystem.DateTime>(out var timestamp))
                    {
                        var managed = new DateTime(timestamp.Ticks);
                        return Collector.CheckpointDate(managed.ToString("yyyy-MM-dd",
                            System.Globalization.CultureInfo.InvariantCulture));
                    }
                    return Collector.CheckpointDate(value.AsString());
                }, true);
                dateDiagnostics[path] = date ?? (bindingType == null ? "unavailable" : "unsupported_format:" + bindingType);
                return date;
            }
            catch (Exception ex)
            {
                dateDiagnostics[path] = "query_failed:" + ex.GetType().Name;
                return null;
            }
        }

        private static void CountStatus(System.Collections.Generic.Dictionary<string, int> counts, string status)
        {
            counts.TryGetValue(status, out var count);
            counts[status] = count + 1;
        }

        private void Finish()
        {
            string file = Path.Combine(run.Directory, "g1-" + Guid.NewGuid().ToString("N") + ".jsonl");
            try
            {
                using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
                {
                    writer.WriteLine(JsonSerializer.Serialize(new
                    {
                        Schema = 1, SteamBuild = "26797085", GameVersion = "27.1.1",
                        InteropFingerprint = "847d56bc0ac698901973d42a1fd35934",
                        run.Career, run.Branch, ExpectedDate = run.GameDate,
                        GameDate = dateCreated != null && observedGameDate == run.GameDate ? observedGameDate : null,
                        ObservedGameDate = observedGameDate, GameDateSource = gameDateSource,
                        DateDiagnostics = dateDiagnostics,
                        DateCreated = dateCreated, BranchEvidence = "operator_label_and_runtime_date_check",
                        run.Warm, ColdWarmEvidence = "operator_label"
                    }));
                    foreach (var player in results) writer.WriteLine(JsonSerializer.Serialize(player));
                    for (int index = next; index < uids.Length; index++)
                        writer.WriteLine(JsonSerializer.Serialize(new PlayerResult
                        {
                            Target = Collector.Names[index], RequestedUid = uids[index],
                            Status = "not_attempted", Reason = stopReason
                        }));
                    var samples = results.Where(p => p.RequestedUid.HasValue).Select(p => p.ElapsedMs);
                    var playerStatuses = new System.Collections.Generic.Dictionary<string, int>();
                    var fieldStatuses = new System.Collections.Generic.Dictionary<string, int>();
                    foreach (var player in results)
                    {
                        CountStatus(playerStatuses, player.Status);
                        foreach (var row in player.Rows)
                        foreach (var field in row.Fields.Values)
                            CountStatus(fieldStatuses, field.Status);
                    }
                    writer.WriteLine(JsonSerializer.Serialize(new
                    {
                        StopReason = stopReason, BatchMs = total.Elapsed.TotalMilliseconds,
                        Attempted = results.Count(p => p.RequestedUid.HasValue),
                        Resolved = results.Count(p => p.Status == "uid_resolved"),
                        P50Ms = Collector.Percentile(samples, .50), P95Ms = Collector.Percentile(samples, .95),
                        BindingReads = results.Sum(p => p.BindingReads),
                        SampledPeakWorkingSetBytes = peakWorkingSet,
                        FrameMeanMs = frames.Count > 0 ? frames.Average() : (double?)null,
                        FrameMaxMs = frames.Count > 0 ? frames.Max() : (double?)null,
                        PlayerStatuses = playerStatuses,
                        FieldStatuses = fieldStatuses
                    }));
                }
                log.LogInfo("G1 wrote " + new FileInfo(file).Length + " bytes to " + Path.GetFileName(file));
            }
            catch (Exception ex)
            {
                log.LogError("G1 output failed: " + ex.GetType().Name);
            }
            finally
            {
                run = null; // One manual batch per process.
            }
        }
    }
}
