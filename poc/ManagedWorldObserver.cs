using System;
using System.Collections.Generic;
using FM.UI;
using Il2CppInterop.Runtime;
using SI.Bindable;
using SI.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace PotentialProject.G1
{
    internal sealed class ManagedWorldObserver : IDisposable
    {
        private Subscription sceneSubscription;
        private Record previousRecord;
        private bool? previousLoading;
        private bool previousReady;
        private bool disposed;
        public WorldSession World { get; } = new WorldSession();
        public SaveEvidence Evidence { get; } = new SaveEvidence();
        public List<string> Observations { get; } = new List<string>();
        public int DroppedObservations { get; private set; }
        public bool LoadingClosed => previousLoading == false;
        public Bindings Bindings { get; private set; }

        public ManagedWorldObserver()
        {
            var changed = DelegateSupport.ConvertDelegate<UnityAction<Scene, Scene>>(
                new Action<Scene, Scene>((oldScene, newScene) =>
                {
                    if (disposed) return;
                    Invalidate();
                    RecordObservation("active_scene_changed");
                }));
            sceneSubscription = new Subscription(
                () => SceneManager.activeSceneChanged += changed,
                () => SceneManager.activeSceneChanged -= changed);
        }

        public void Observe()
        {
            var modules = Resources.FindObjectsOfTypeAll<LoadGameHandlerModule>();
            var module = modules.Length == 1 ? modules[0] : null;
            var provider = module == null ? null : module.m_loadingScreenProvider;
            bool? loading = provider == null ? (bool?)null : provider.IsScreenOpen();
            var record = module == null ? null : module.m_loadGameDataRecord;
            // Opaque reference comparison only. No paths, filenames, or record payloads are exported.
            if ((record == null) != (previousRecord == null) ||
                (record != null && !Il2CppSystem.Object.ReferenceEquals(record, previousRecord)))
            {
                Invalidate();
                if (record != null) Evidence.Candidate();
                RecordObservation(record == null ? "load_record_cleared" : "load_record_candidate_changed");
                previousRecord = record;
            }

            if (loading != previousLoading)
            {
                Invalidate();
                if (loading == true) Evidence.Candidate();
                RecordObservation(loading == true ? "loading_screen_open_candidate" :
                    loading == false ? "loading_screen_closed_candidate" : "loading_screen_unavailable");
                previousLoading = loading;
            }

            var manager = MultiplayerManager.Instance;
            var scene = SceneManager.GetActiveScene();
            var caches = Resources.FindObjectsOfTypeAll<GameStateCache>();
            var cache = caches.Length == 1 ? caches[0] : null;
            Bindings current = cache == null ? null : cache.m_bindings;
            if (Bindings != null && (current == null || !Il2CppSystem.Object.ReferenceEquals(Bindings, current)))
                Invalidate();
            Bindings = current;

            // An absent loading indicator is ambiguous and therefore blocks B.
            bool candidateReady = manager != null && manager.GameState == GameState.GameWorld &&
                scene.IsValid() && scene.isLoaded && current != null && loading == false;
            World.Observe(candidateReady, scene.handle, cache == null ? 0 : cache.GetInstanceID(), Time.frameCount);
            if (World.Ready != previousReady)
            {
                RecordObservation(World.Ready ? "world_ready_candidate" : "world_not_ready");
                previousReady = World.Ready;
            }
        }

        public string ReadDate(string name, BindingTrace trace = null)
        {
            if (Bindings == null) return null;
            using (var probe = new ProbeBindings(Bindings, trace))
            using (var lease = probe.Bind(name, true))
                return name == "game.DateCreated"
                    ? Collector.CheckpointDate(lease.Get()?.AsString()) : ProbeBindings.Date(lease.Get());
        }

        private void Invalidate()
        {
            World.Invalidate();
            Evidence.Invalidate();
        }

        private void RecordObservation(string signal)
        {
            if (Observations.Count == 128) { DroppedObservations++; return; }
            Observations.Add(Time.frameCount + ":" + World.Generation + ":" + signal);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            sceneSubscription.Dispose();
            sceneSubscription = null;
            previousRecord = null;
            Bindings = null;
            Invalidate();
        }
    }
}
