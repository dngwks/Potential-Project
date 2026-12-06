using System;
using System.Collections.Generic;
using FM.UI;
using FM.UI.VisualFunctions;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SI.Bindable;
using SI.Core;

namespace PotentialProject.G1
{
    internal sealed class ProbeBindings : IDisposable
    {
        private readonly Bindings bindings;
        private Bindings.Key root;
        private readonly Il2CppSystem.Object owner = new Il2CppSystem.Object();

        public ProbeBindings(Bindings bindings)
        {
            this.bindings = bindings;
            var path = Span("potentialProjectG1_" + Guid.NewGuid().ToString("N"));
            root = bindings.Create(ref path, Bindings.NodeFlags.Default);
        }

        private static Il2CppSystem.ReadOnlySpan<char> Span(string path) =>
            new Il2CppSystem.ReadOnlySpan<char>(new Il2CppStructArray<char>(path.ToCharArray()));

        // Only probe-owned nodes may be set.
        public void SetLocal(string name, TypedValue value)
        {
            var path = Span(name);
            bindings.Set(ref root, ref path, value, Bindings.NodeFlags.Default, Bindings.SetFlags.Default);
        }

        public ValueLease Bind(string name, bool global = false)
        {
            var path = Span(name);
            var lease = new ValueLease(bindings);
            try
            {
                var key = global ? bindings.Bind(ref path, owner, lease.Callback)
                    : bindings.Bind(ref root, ref path, owner, lease.Callback);
                lease.Attach(key);
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }

        public void Dispose() => bindings.Remove(ref root);

        internal sealed class ValueLease : IDisposable
        {
            private readonly Bindings bindings;
            private Bindings.Key key;
            private bool live;
            private readonly BindingNotification notification = new BindingNotification();
            public Bindings.ValueChangedCallback Callback { get; }

            public ValueLease(Bindings bindings)
            {
                this.bindings = bindings;
                Callback = DelegateSupport.ConvertDelegate<Bindings.ValueChangedCallback>(
                    new Action<Bindings.Key, TypedValue>((ignored, value) => notification.Signal()));
            }

            public void Attach(Bindings.Key value) { key = value; live = true; }
            public TypedValue Get()
            {
                if (!live) throw new ObjectDisposedException(nameof(ValueLease));
                // Notification is only a hint. Get is still required on every sampled frame.
                notification.Take();
                var value = bindings.Get(ref key);
                return value == null || value.IsNull ? null : value;
            }
            public void Dispose()
            {
                notification.Close();
                if (!live) return;
                live = false;
                bindings.Unbind(ref key, Callback);
            }
        }

        public static string Date(TypedValue value)
        {
            if (value == null) return null;
            var date = FM.GamePlugin.GameDate.ToDateTime(GameDateFunctions.GetGameDate(value));
            var managed = new System.DateTime(date.Ticks);
            return managed.Year >= 1900 && managed.Year < 2200
                ? managed.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : null;
        }
    }

    internal sealed class FmSource : IPlayerBindings
    {
        private readonly ProbeBindings probe;

        public FmSource(Bindings bindings, int uid)
        {
            probe = new ProbeBindings(bindings);
            try { probe.SetLocal("person", TypedValue.Create<Il2CppSystem.Object>(new PersonReference(uid))); }
            catch { probe.Dispose(); throw; }
        }

        public IFieldLease Bind(string path, FieldKind kind) => new FieldLease(probe.Bind(path), kind);
        public IListLease BindList(string path) => new ListLease(probe, probe.Bind(path));
        public void Dispose() => probe.Dispose();

        private sealed class FieldLease : IFieldLease
        {
            private readonly ProbeBindings.ValueLease lease;
            private readonly FieldKind kind;
            public FieldLease(ProbeBindings.ValueLease lease, FieldKind kind) { this.lease = lease; this.kind = kind; }

            public FieldRead Read()
            {
                var value = lease.Get();
                if (value == null) return FieldRead.FromValue(kind, null);
                if (kind == FieldKind.Date)
                {
                    var date = ProbeBindings.Date(value);
                    return date == null ? new FieldRead("invalid_value") : FieldRead.FromValue(kind, date);
                }
                var numeric = value.TryCast<NumericTypedValue>();
                if (numeric == null) return new FieldRead("invalid_type");
                string type = value.DataType?.FullName;
                if (type == "System.Byte" || type == "System.SByte" || type == "System.Int16" ||
                    type == "System.UInt16" || type == "System.Int32" || type == "System.UInt32" ||
                    type == "System.Int64" || type == "System.UInt64")
                {
                    if (kind == FieldKind.Real || kind == FieldKind.SignedReal)
                        return numeric.TryGet<double>(out var real) ? FieldRead.FromValue(kind, real) : new FieldRead("invalid_type");
                    return numeric.TryGet<long>(out var whole) ? FieldRead.FromValue(kind, whole) : new FieldRead("invalid_type");
                }
                if ((kind == FieldKind.Real || kind == FieldKind.SignedReal) &&
                    (type == "System.Double" || type == "System.Single") && numeric.TryGet<double>(out var number))
                    return FieldRead.FromValue(kind, number);
                return new FieldRead("invalid_type");
            }

            public void Dispose() => lease.Dispose();
        }

        private sealed class ListLease : IListLease
        {
            private readonly ProbeBindings probe;
            private readonly ProbeBindings.ValueLease lease;
            private readonly Dictionary<int, Il2CppSystem.Object> rows = new Dictionary<int, Il2CppSystem.Object>();
            private Il2CppSystem.Object snapshot;
            private Il2CppSystem.Collections.IList list;
            private Il2CppSystem.Collections.ICollection collection;
            private int count;

            public ListLease(ProbeBindings probe, ProbeBindings.ValueLease lease)
            {
                this.probe = probe;
                this.lease = lease;
            }

            public int Count()
            {
                var value = lease.Get();
                if (value == null) return -1;
                snapshot = value.Get();
                list = snapshot?.TryCast<Il2CppSystem.Collections.IList>();
                collection = snapshot?.TryCast<Il2CppSystem.Collections.ICollection>();
                if (list == null || collection == null) return -2;
                count = collection.Count;
                return count;
            }

            public bool ContainsSameList()
            {
                var current = lease.Get()?.Get();
                return current != null && Il2CppSystem.Object.ReferenceEquals(snapshot, current) &&
                    collection.Count == count;
            }

            public bool Select(int index)
            {
                var item = list[index];
                rows.Add(index, item);
                if (item == null) return false;
                probe.SetLocal("stats", item.TryCast<TypedValue>() ?? TypedValue.Create<Il2CppSystem.Object>(item));
                return true;
            }

            public bool SameRow(int index)
            {
                var current = list[index];
                var previous = rows[index];
                return previous == null ? current == null :
                    current != null && Il2CppSystem.Object.ReferenceEquals(previous, current);
            }

            public void Dispose()
            {
                try { if (rows.Count != 0) probe.SetLocal("stats", TypedValue.Null); }
                finally { lease.Dispose(); }
            }
        }
    }
}
