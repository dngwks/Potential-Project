using System;
using SI.Bindable;
using SI.Core;
using FM.UI;

namespace PotentialProject.G1
{
    internal interface IPlayerReferenceSource : IDisposable
    {
        string Path { get; }
        string Context { get; }
        int Count();
        PlayerReferenceLease At(int index);
        bool Validate();
    }

    internal sealed class PlayerReferenceLease : IDisposable
    {
        private readonly ScopedReference<TypedValue> reference;
        public string Source { get; }
        public string Context { get; }

        public PlayerReferenceLease(TypedValue value, string source, string context, Func<bool> current)
        {
            reference = new ScopedReference<TypedValue>(value, current);
            Source = source;
            Context = context;
        }

        public bool IsCurrent() => reference.IsCurrent();
        public TypedValue Value => reference.Value;
        public void Dispose() => reference.Dispose();
    }

    internal sealed class UidConstructedReferenceSource : IPlayerReferenceSource
    {
        private readonly int uid;
        private readonly Func<bool> world;
        private readonly string context;
        private bool disposed;
        public string Path => "PersonReference(Int32)";
        public string Context => context;

        public UidConstructedReferenceSource(uint uid, string context, Func<bool> world)
        {
            if (!ScalarNumber.SupportsInt32Constructor(uid)) throw new ArgumentOutOfRangeException(nameof(uid));
            this.uid = checked((int)uid);
            this.context = context;
            this.world = world;
        }

        public int Count() => disposed ? -2 : 1;
        public bool Validate() => !disposed && world();
        public PlayerReferenceLease At(int index)
        {
            if (index != 0 || disposed || !world()) throw new InvalidOperationException("reference_invalidated");
            var reference = TypedValue.Create<Il2CppSystem.Object>(new PersonReference(uid));
            return new PlayerReferenceLease(reference, Path, Context, () => !disposed && world());
        }
        public void Dispose() => disposed = true;
    }

    internal sealed class FmRosterReferenceSource : IPlayerReferenceSource
    {
        internal const int MaxRows = 128;
        private readonly ProbeBindings probe;
        private readonly ProbeBindings.ValueLease lease;
        private readonly Func<bool> world;
        private Il2CppSystem.Object rootObject;
        private Il2CppSystem.Collections.IList list;
        private Il2CppSystem.Collections.ICollection collection;
        private RosterSnapshot<Il2CppSystem.Object> snapshot;
        private bool disposed;
        public string Path { get; }
        public string Context { get; }

        public FmRosterReferenceSource(Bindings bindings, string path, string context, BindingTrace trace, Func<bool> world)
        {
            Path = path;
            Context = context;
            this.world = world;
            probe = new ProbeBindings(bindings, trace);
            try { lease = probe.Bind(path, true); }
            catch { probe.Dispose(); throw; }
        }

        public int Count()
        {
            if (disposed || !world()) return -2;
            var value = lease.Get();
            if (value == null) return lease.LastState == "invalid_key" ? -2 : -1;
            rootObject = value.Get();
            list = rootObject?.TryCast<Il2CppSystem.Collections.IList>();
            collection = rootObject?.TryCast<Il2CppSystem.Collections.ICollection>();
            if (list == null || collection == null) return -2;
            int count = collection.Count;
            if (count > 0 && count <= MaxRows)
                snapshot = new RosterSnapshot<Il2CppSystem.Object>(count, i => list[i], SameReference);
            return count;
        }

        public PlayerReferenceLease At(int index)
        {
            if (!IsCurrent(index)) throw new InvalidOperationException("roster_changed");
            var row = snapshot[index];
            if (row == null) return null;
            var value = row.TryCast<TypedValue>() ?? TypedValue.Create<Il2CppSystem.Object>(row);
            return new PlayerReferenceLease(value, Path, Context, () => IsCurrent(index));
        }

        public string LastState => lease.LastState;

        public ProbeBindings.ValueLease BindOriginalRow(int index)
        {
            if (!IsCurrent(index)) throw new InvalidOperationException("roster_changed");
            string segment = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return probe.Bind(segment, parent: lease, label: Path + "." + segment);
        }

        public ProbeBindings.ValueLease BindOriginalField(ProbeBindings.ValueLease row, string field) =>
            probe.Bind(field, parent: row, label: Path + ".<row>." + field);

        public bool MatchesOriginalRow(int index, TypedValue value)
        {
            if (!IsCurrent(index) || value == null || value.IsNull) return false;
            return SameReference(snapshot[index], value) || SameReference(snapshot[index], value.Get()) ||
                MatchWrapped(snapshot[index], value);
        }

        private static bool MatchWrapped(Il2CppSystem.Object item, TypedValue value)
        {
            var wrapped = item?.TryCast<TypedValue>();
            var payload = wrapped?.Get();
            return payload != null && SameReference(payload, value.Get());
        }

        private bool IsCurrent(int index)
        {
            if (disposed || !world() || snapshot == null) return false;
            var current = lease.GetRaw(record: false)?.Get();
            return SameReference(rootObject, current) && snapshot.Matches(index, collection.Count, i => list[i]);
        }

        public bool Validate()
        {
            if (disposed || !world() || snapshot == null) return false;
            return SameReference(rootObject, lease.GetRaw(record: false)?.Get()) && snapshot.MatchesAll(collection.Count, i => list[i]);
        }

        private static bool SameReference(Il2CppSystem.Object expected, Il2CppSystem.Object observed) =>
            expected == null ? observed == null : observed != null && Il2CppSystem.Object.ReferenceEquals(expected, observed);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            snapshot = null;
            list = null;
            collection = null;
            rootObject = null;
            try { lease.Dispose(); }
            finally { probe.Dispose(); }
        }
    }
}
