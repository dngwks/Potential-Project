using System;

namespace PotentialProject.G1
{
    internal sealed class WorldSession
    {
        private int scene;
        private int cache;
        private bool initialized;
        private int firstFrame;
        public long Generation { get; private set; }
        public bool Ready { get; private set; }

        public void Invalidate()
        {
            Generation++;
            Ready = false;
            initialized = false;
        }

        public void Observe(bool ready, int sceneId, int cacheId, int frame)
        {
            if (!ready)
            {
                if (initialized || Ready) Invalidate();
                return;
            }
            if (!initialized || scene != sceneId || cache != cacheId)
            {
                Invalidate();
                scene = sceneId;
                cache = cacheId;
                initialized = true;
                firstFrame = frame;
                return;
            }
            Ready = frame != firstFrame;
        }

        public bool Continues(long generation) => Ready && Generation == generation;
    }

    // The runtime adapter only supplies candidate observations. Success and
    // failure are modeled here for a future verified, correlated FM event.
    internal sealed class SaveEvidence
    {
        private long pending;
        private long lastRequest;
        private long requestGeneration;
        private bool confirmed;
        public bool HasCandidate { get; private set; }
        public bool Pending => pending != 0;
        public long ConfirmedGeneration { get; private set; }

        public void Candidate() => HasCandidate = true;

        public bool Request(long id, WorldSession world)
        {
            if (id <= lastRequest) return false;
            lastRequest = id;
            pending = id;
            requestGeneration = world.Generation;
            world.Invalidate();
            confirmed = false;
            Candidate();
            return true;
        }

        public bool Complete(long id, bool success, bool observedFileMatches, WorldSession world)
        {
            if (!Pending || id != pending) return false;
            pending = 0;
            confirmed = success && observedFileMatches && world.Ready && world.Generation != requestGeneration;
            ConfirmedGeneration = confirmed ? world.Generation : 0;
            return confirmed;
        }

        public void Invalidate()
        {
            pending = 0;
            confirmed = false;
        }

        public string Grade(WorldSession world)
        {
            if (!world.Ready || Pending) return "E0";
            if (confirmed && world.Continues(ConfirmedGeneration)) return "E3";
            return HasCandidate ? "E2" : "E1";
        }

        public bool AllowsIntegration(WorldSession world, long generation) =>
            Grade(world) == "E3" && world.Continues(generation);
    }

    internal sealed class Subscription : IDisposable
    {
        private Action detach;

        public Subscription(Action attach, Action detach)
        {
            this.detach = detach;
            try { attach(); }
            catch (Exception activation)
            {
                try { Dispose(); }
                catch (Exception cleanup) { throw new AggregateException("subscription_cleanup_failed", activation, cleanup); }
                throw;
            }
        }

        public void Dispose()
        {
            var release = detach;
            detach = null;
            release?.Invoke();
        }
    }

    internal sealed class BindingNotification
    {
        private int state;

        // 0 = waiting, 1 = signaled, 2 = closed. A callback cannot reopen a lease.
        public void Signal() => System.Threading.Interlocked.CompareExchange(ref state, 1, 0);
        public bool Take() => System.Threading.Interlocked.CompareExchange(ref state, 0, 1) == 1;
        public void Close() => System.Threading.Interlocked.Exchange(ref state, 2);
    }
}
