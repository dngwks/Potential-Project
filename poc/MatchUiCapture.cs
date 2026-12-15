using System;
using System.Reflection;
using FM.Match;
using HarmonyLib;

namespace PotentialProject.G1
{
    internal sealed class MatchUiCapture : IDisposable
    {
        private const string Owner = "potentialproject.g1.match-identity";
        private static volatile MatchUiCapture active;
        private volatile bool callbackThreadChanged;
        private readonly Harmony harmony = new Harmony(Owner);
        private readonly MethodInfo initialise;
        private readonly MethodInfo shutdown;
        private readonly int thread = Environment.CurrentManagedThreadId;

        public MatchCapturePolicy Policy { get; } = new MatchCapturePolicy();
        public FMMatchUIComponent Ui { get; private set; }
        public MatchPlaybackController Playback { get; private set; }
        private string status = "waiting_for_match_initialised";
        public string Status => callbackThreadChanged ? "capture_thread_changed" : status;
        public bool Available => !callbackThreadChanged && Policy.Available;

        public MatchUiCapture()
        {
            if (active != null) throw new InvalidOperationException("match_hook_already_registered");
            initialise = AccessTools.DeclaredMethod(typeof(FMMatchUIComponent), "MatchInitialised",
                new[] { typeof(MatchSetup).MakeByRefType() });
            shutdown = AccessTools.DeclaredMethod(typeof(FMMatchUIComponent), "Shutdown", Type.EmptyTypes);
            if (initialise == null || shutdown == null)
                throw new InvalidOperationException("match_hook_signature_missing");
            if (HasOwnPatch(initialise) || HasOwnPatch(shutdown))
                throw new InvalidOperationException("match_hook_owner_present");
            active = this;
            try
            {
                harmony.Patch(initialise, postfix: new HarmonyMethod(typeof(MatchUiCapture), nameof(AfterInitialised)));
                harmony.Patch(shutdown, postfix: new HarmonyMethod(typeof(MatchUiCapture), nameof(AfterShutdown)));
                if (!HasOwnPatch(initialise) || !HasOwnPatch(shutdown))
                    throw new InvalidOperationException("match_hook_installation_unverified");
            }
            catch { Dispose(); throw; }
        }

        private static bool HasOwnPatch(MethodBase method)
        {
            var info = Harmony.GetPatchInfo(method);
            if (info == null) return false;
            foreach (var owner in info.Owners)
                if (owner == Owner) return true;
            return false;
        }

        // Harmony supplies the original by-ref argument. This postfix only reads it.
        private static void AfterInitialised(FMMatchUIComponent __instance, ref MatchSetup __0)
        {
            var observer = active;
            if (observer == null) return;
            try
            {
                if (Environment.CurrentManagedThreadId != observer.thread)
                {
                    observer.callbackThreadChanged = true;
                    return;
                }
                var playback = __0?.MatchPlaybackController;
                observer.Policy.Capture(Same(observer.Ui, __instance) && Same(observer.Playback, playback));
                if (!observer.Policy.Available || __instance == null || playback == null)
                {
                    observer.Invalidate("capture_ambiguous_or_incomplete");
                    return;
                }
                observer.Ui = __instance;
                observer.Playback = playback;
                observer.status = "captured";
            }
            catch (Exception) { observer.Invalidate("capture_failed"); }
        }

        private static void AfterShutdown(FMMatchUIComponent __instance)
        {
            var observer = active;
            if (observer == null) return;
            try
            {
                if (Environment.CurrentManagedThreadId != observer.thread)
                {
                    observer.callbackThreadChanged = true;
                    return;
                }
                if (Same(observer.Ui, __instance)) observer.Invalidate("match_shutdown");
            }
            catch (Exception) { observer.Invalidate("shutdown_observation_failed"); }
        }

        public static bool Same(Il2CppSystem.Object a, Il2CppSystem.Object b) =>
            a != null && b != null && Il2CppSystem.Object.ReferenceEquals(a, b);

        private void Invalidate(string status)
        {
            Policy.Invalidate();
            Ui = null;
            Playback = null;
            this.status = status;
        }

        public void Dispose()
        {
            if (!ReferenceEquals(active, this)) return;
            active = null;
            Invalidate("disposed");
            try { harmony.Unpatch(initialise, HarmonyPatchType.Postfix, Owner); }
            finally { harmony.Unpatch(shutdown, HarmonyPatchType.Postfix, Owner); }
            if (HasOwnPatch(initialise) || HasOwnPatch(shutdown))
                throw new InvalidOperationException("match_hook_cleanup_unverified");
        }
    }
}
