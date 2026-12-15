using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace PotentialProject.G1
{
    internal sealed class BindingEvent
    {
        public int Sequence { get; set; }
        public double ElapsedMs { get; set; }
        public int Frame { get; set; }
        public string Path { get; set; }
        public string Operation { get; set; }
        public string State { get; set; }
        public string Type { get; set; }
    }

    internal sealed class BindingTrace
    {
        private const int Capacity = 1024;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<BindingEvent> events = new List<BindingEvent>();
        private int sequence;
        private int frame;
        public int Dropped { get; private set; }
        public bool CleanupFailed { get; private set; }
        public void MarkFrame(int current) => Volatile.Write(ref frame, current);

        public void Add(string path, string operation, string state, string type = null)
        {
            lock (events)
            {
                if (operation == "cleanup_failed") CleanupFailed = true;
                if (events.Count >= Capacity) { Dropped++; return; }
                events.Add(new BindingEvent
                {
                    Sequence = ++sequence, ElapsedMs = clock.Elapsed.TotalMilliseconds, Frame = Volatile.Read(ref frame),
                    Path = path, Operation = operation, State = state, Type = type
                });
            }
        }

        public BindingEvent[] Snapshot()
        {
            lock (events) return events.ToArray();
        }
    }

    internal sealed class BindingCallbackTrace
    {
        private int state;
        private readonly BindingTrace trace;
        private readonly string path;
        public BindingCallbackTrace(BindingTrace trace, string path) { this.trace = trace; this.path = path; }
        public void Publish() => Volatile.Write(ref state, 1);
        public void Close() => Volatile.Write(ref state, 2);

        // Only inspect the managed argument here. Engine value reads are confined to the polling thread.
        public void Signal(bool hasWrapper)
        {
            int current = Volatile.Read(ref state);
            trace?.Add(path, current == 0 ? "callback_during_bind" : current == 1 ? "callback" : "late_callback",
                hasWrapper ? "wrapper_present" : "managed_null");
        }
    }

    internal static class BindingControl
    {
        public static string Classify(bool keyValid, bool hasWrapper, bool isNull) =>
            !keyValid ? "invalid_key" : !hasWrapper ? "managed_null" : isNull ? "typed_null" : "value_present";

        public static string SetOutcome(bool validKey, bool readbackMatches) =>
            !validKey ? "set_key_invalid" : !readbackMatches ? "readback_mismatch" : "readback_match";

        public static bool Passes(string set, bool scalarMatches, string negative) =>
            set == "readback_match" && scalarMatches &&
            (negative == "invalid_key" || negative == "managed_null" || negative == "typed_null");
    }

    internal sealed class BindingPublicationException : InvalidOperationException
    {
        public BindingPublicationException(string status) : base(status) { }
    }
}
