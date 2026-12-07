using System;
using System.Collections.Generic;
using System.Diagnostics;
using FM.Match;
using FM.UI;
using Il2CppInterop.Runtime;
using SI.Bindable;
using SI.Core;

namespace PotentialProject.G1
{
    internal sealed class MatchIdentityProbe
    {
        private readonly MatchUiCapture capture;
        private readonly FMMatchUIComponent ui;
        private readonly MatchPlaybackController playback;
        private readonly MatchReference fixture;
        private readonly Bindings bindings;
        private readonly Il2CppSystem.Collections.Generic.Dictionary<long, MatchPlayerReference> players;
        private readonly int count;
        private readonly bool kickedOff;
        private readonly int? timeSlice;
        private readonly BindingTrace trace;
        private readonly Func<bool> worldCurrent;
        private readonly MatchIdentityResult result;
        private MatchPlayerReference selected;
        private long selectedKey;
        private string persistentIdentity;

        public string Outcome { get; private set; } = "match_identity_incomplete";

        public MatchIdentityProbe(MatchUiCapture capture, BindingTrace trace, Func<bool> worldCurrent,
            MatchIdentityResult result)
        {
            this.capture = capture;
            this.trace = trace;
            this.worldCurrent = worldCurrent;
            this.result = result;
            ui = capture.Ui;
            playback = capture.Playback;
            bindings = ui?.m_bindingSubsystem;
            players = ui?.m_players;
            count = players?.Count ?? 0;
            fixture = playback?.MatchReference;
            kickedOff = playback != null && playback.MatchKickedOff;
            timeSlice = ui?.m_currentMatchFrame?.CurrentTimeSlice;
            result.Phase = kickedOff ? "paused_after_kickoff" : "before_kickoff";

            result.RosterCount = players == null ? (int?)null : count;
        }

        public static string ReadyState(MatchUiCapture capture)
        {
            if (!capture.Available || capture.Ui == null || capture.Playback == null) return capture.Status;
            var playback = capture.Playback;
            if (playback.IsPastMatch || playback.IsMultiplayerMatch || playback.IsSpectatingMatch ||
                !MatchIdentity.AllowsPhase(playback.MatchKickedOff, playback.IsPausedLocally,
                    capture.Ui.m_currentMatchFrame?.ClockMinutes))
                return "match_phase_blocked";
            var fixture = playback.MatchReference;
            if (capture.Ui.m_bindingSubsystem == null || fixture == null)
                return "match_context_not_ready";
            var players = capture.Ui.m_players;
            if (players == null || players.Count == 0) return "match_roster_not_ready";
            return players.Count <= MatchIdentity.MaxPlayers ? "ready_candidate" : "match_roster_limit";
        }

        public bool Current()
        {
            if (!worldCurrent() || !capture.Available || !MatchUiCapture.Same(ui, capture.Ui) ||
                !MatchUiCapture.Same(playback, capture.Playback) ||
                !MatchUiCapture.Same(bindings, ui.m_bindingSubsystem) ||
                !MatchUiCapture.Same(fixture, playback.MatchReference) ||
                !MatchUiCapture.Same(players, ui.m_players) || players.Count != count ||
                playback.MatchKickedOff != kickedOff || ui.m_currentMatchFrame?.CurrentTimeSlice != timeSlice ||
                !MatchIdentity.AllowsPhase(kickedOff, playback.IsPausedLocally, ui.m_currentMatchFrame?.ClockMinutes))
                return false;
            return selected == null || players.TryGetValue(selectedKey, out var current) &&
                MatchUiCapture.Same(selected, current);
        }

        public IEnumerable<int> Run()
        {
            if (!Current()) { Outcome = "match_context_invalidated"; yield break; }
            persistentIdentity = TryPersistentIdentity();
            result.PersistentIdentityStatus = string.IsNullOrWhiteSpace(persistentIdentity) ? "unavailable" : "observed";
            var fixtureInput = TypedValue.Create<MatchReference>(fixture);
            try
            {
                using (var root = new ProbeBindings(bindings, trace))
                {
                    result.FixturePublication = Publish(root, "match", fixtureInput);
                    if (result.FixturePublication != "readback_match") { Outcome = "fixture_publication_failed"; yield break; }
                    foreach (int frame in Read(root, "match.FixtureDate", ReadFixtureDate))
                        yield return frame;
                    if (Outcome != "match_identity_incomplete")
                    {
                        if (Outcome.StartsWith("match.FixtureDate:", StringComparison.Ordinal))
                        {
                            result.FixtureDateStatus = Outcome.Substring("match.FixtureDate:".Length);
                            Outcome = result.FixtureStatus = "fixture_date_unavailable";
                        }
                        yield break;
                    }
                    if (result.FixtureDate != MatchIdentity.Date)
                    {
                        Outcome = result.FixtureStatus = MatchIdentity.FixtureStatus(result.FixtureDate, null, null);
                        yield break;
                    }
                    foreach (int frame in Read(root, "match.HomeTeam.Club.UniqueId", value => result.HomeTeam = ReadUid(value, out _)))
                        yield return frame;
                    if (Outcome != "match_identity_incomplete") yield break;
                    foreach (int frame in Read(root, "match.AwayTeam.Club.UniqueId", value => result.AwayTeam = ReadUid(value, out _)))
                        yield return frame;
                    if (Outcome != "match_identity_incomplete") yield break;
                    result.FixtureStatus = MatchIdentity.FixtureStatus(result.FixtureDate, result.HomeTeam, result.AwayTeam);
                    if (result.FixtureStatus != "fixture_verified")
                    {
                        Outcome = result.FixtureStatus;
                        yield break;
                    }
                }
            }
            finally { GC.KeepAlive(fixtureInput); }

            foreach (var entry in SnapshotPlayers())
            {
                selectedKey = entry.Key;
                selected = entry.Value;
                if (!Current()) { Outcome = "match_context_invalidated"; yield break; }
                foreach (int frame in ReadCandidate()) yield return frame;
                if (Outcome != "match_identity_incomplete") yield break;
                selected = null;
                yield return 0;
            }
            Outcome = "target_absent_or_unresolved";
        }

        private List<(long Key, MatchPlayerReference Value)> SnapshotPlayers()
        {
            var snapshot = new List<(long Key, MatchPlayerReference Value)>(count);
            var entries = players.GetEnumerator();
            try
            {
                while (entries.MoveNext())
                {
                    var entry = entries.Current;
                    if (entry.Value != null) snapshot.Add((entry.Key, entry.Value));
                    if (snapshot.Count > count) throw new InvalidOperationException("match_roster_changed");
                }
            }
            finally { entries.Dispose(); }
            return snapshot;
        }

        private IEnumerable<int> ReadCandidate()
        {
            var input = TypedValue.Create<MatchPlayerReference>(selected);
            result.ReferenceStatus = "fm_reference_selected";
            result.ReferenceType = selected.GetIl2CppType()?.FullName;
            try
            {
                using (var root = new ProbeBindings(bindings, trace))
                {
                    result.Publication = Publish(root, "player", input);
                    if (result.Publication != "readback_match") { Outcome = "player_publication_failed"; yield break; }
                    uint? uid = null;
                    ScalarRead raw = null;
                    result.CandidatesRead++;
                    foreach (int frame in Read(root, "player.Person.UniqueId", value => uid = ReadUid(value, out raw)))
                        yield return frame;
                    if (Outcome != "match_identity_incomplete") yield break;
                    if (!uid.HasValue)
                    {
                        result.UidRead = raw;
                        Outcome = "candidate_uid_unresolved";
                        yield break;
                    }
                    if (uid != MatchIdentity.Uid)
                    {
                        result.NonTargetUids++;
                        yield break;
                    }

                    result.ReferenceStatus = "target_uid_matched";
                    result.ReturnedUid = uid;
                    result.UidRead = raw;
                    foreach (int frame in Read(root, "player.Person.DateOfBirth", ReadBirthDate)) yield return frame;
                    if (Outcome == "match_identity_incomplete")
                        Outcome = Current() ? MatchIdentity.Verify(result.ReturnedUid, result.BirthDate)
                            : "match_context_invalidated";
                }
            }
            finally { GC.KeepAlive(input); }
        }

        private IEnumerable<int> Read(ProbeBindings root, string path, Action<TypedValue> copy)
        {
            if (!Current()) { Outcome = "match_context_invalidated"; yield break; }
            using (var lease = root.Bind(path))
            {
                var timer = Stopwatch.StartNew();
                for (int frames = 0;; frames++)
                {
                    if (!Current()) { Outcome = "match_context_invalidated"; yield break; }
                    var value = lease.GetRaw();
                    if (lease.LastState == "invalid_key") { Outcome = path + ":invalid_key"; yield break; }
                    if (lease.LastState == "value_present")
                    {
                        copy(value);
                        if (!Current()) Outcome = "match_context_invalidated";
                        else if (timer.ElapsedMilliseconds >= MatchIdentity.MaxMs) Outcome = path + ":timeout";
                        yield break;
                    }
                    if (!MatchIdentity.WaitAllowed(frames, timer.ElapsedMilliseconds))
                    {
                        Outcome = path + ":" + lease.LastState + ":timeout";
                        yield break;
                    }
                    yield return 0;
                }
            }
        }

        private static uint? ReadUid(TypedValue value, out ScalarRead raw)
        {
            raw = FmNumberDecoder.Read(value, true);
            return raw.Status == "decoded" && raw.Number.TryUid(out uint uid) ? (uint?)uid : null;
        }

        private string TryPersistentIdentity()
        {
            try { return fixture?.GetPersistentIdentity(); }
            catch (Exception) { return null; } // Optional evidence cannot block the probe.
        }

        public bool PersistentIdentityCurrent()
        {
            var current = TryPersistentIdentity();
            bool same = MatchIdentity.PersistentIdentityContinues(persistentIdentity, current);
            result.PersistentIdentityStatus = !same ? "changed" :
                string.IsNullOrWhiteSpace(persistentIdentity) || string.IsNullOrWhiteSpace(current)
                    ? "unavailable" : "matched";
            return same;
        }

        private void ReadFixtureDate(TypedValue value)
        {
            try
            {
                result.FixtureDateDeclaredType = value.DataType?.FullName;
                result.FixtureDate = ProbeBindings.Date(value);
                result.FixtureDateStatus = result.FixtureDate == null ? "invalid_date" : "decoded";
            }
            catch (Exception ex) { result.FixtureDateStatus = "conversion_failed:" + ex.GetType().Name; }
        }

        private void ReadBirthDate(TypedValue value)
        {
            result.BirthDateDeclaredType = value.DataType?.FullName;
            result.BirthDateWrapperType = value.GetIl2CppType()?.FullName;
            result.BirthDatePayloadType = value.Get()?.GetIl2CppType()?.FullName;
            result.BirthDate = ProbeBindings.Date(value);
            result.BirthDateStatus = result.BirthDate == null ? "invalid_date" : "decoded";
        }

        private static string Publish(ProbeBindings root, string name, TypedValue input)
        {
            if (!root.TrySetReadback(name, input, out var output)) return "set_key_invalid";
            if (output == null) return "managed_null";
            if (output.IsNull) return "typed_null";
            return MatchUiCapture.Same(input, output) || MatchUiCapture.Same(input.Get(), output.Get())
                ? "readback_match" : "readback_mismatch";
        }
    }
}
