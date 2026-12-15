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
        private readonly BindingTrace trace;
        private bool rootLive;

        public ProbeBindings(Bindings bindings, BindingTrace trace = null)
        {
            this.bindings = bindings;
            this.trace = trace;
            var path = Span("potentialProjectG1_" + Guid.NewGuid().ToString("N"));
            root = bindings.Create(ref path, Bindings.NodeFlags.Default);
            rootLive = root.IsValid();
            trace?.Add("probe_root", "create", rootLive ? "valid_key" : "invalid_key");
            if (!rootLive) throw new InvalidOperationException("invalid_binding_root");
        }

        private static Il2CppSystem.ReadOnlySpan<char> Span(string path) =>
            new Il2CppSystem.ReadOnlySpan<char>(new Il2CppStructArray<char>(path.ToCharArray()));

        // Only probe-owned nodes may be set.
        public void SetLocal(string name, TypedValue value)
        {
            var key = SetLocalKey(name, value);
            if (!key.IsValid()) throw new InvalidOperationException("set_key_invalid");
        }

        private Bindings.Key SetLocalKey(string name, TypedValue value)
        {
            var path = Span(name);
            return bindings.Set(ref root, ref path, value, Bindings.NodeFlags.Default, Bindings.SetFlags.Default);
        }

        public string SetChecked(string name, TypedValue value, Func<TypedValue, bool> matches)
        {
            if (!TrySetReadback(name, value, out var returned)) return BindingControl.SetOutcome(false, false);
            return BindingControl.SetOutcome(true, matches(returned));
        }

        public bool TrySetReadback(string name, TypedValue value, out TypedValue returned)
        {
            Bindings.Key key;
            try { key = SetLocalKey(name, value); }
            catch (Exception ex) { trace?.Add(name, "set_failed", ex.GetType().Name); throw; }
            bool valid = key.IsValid();
            trace?.Add(name, "set", valid ? "valid_key" : "invalid_key");
            returned = null;
            if (!valid) return false;
            returned = bindings.Get(ref key);
            trace?.Add(name, "set_readback", BindingControl.Classify(true, returned != null,
                returned != null && returned.IsNull), returned?.DataType?.FullName);
            return true;
        }

        public ValueLease Bind(string name, bool global = false, ValueLease parent = null, string label = null)
        {
            var path = Span(name);
            var lease = new ValueLease(bindings, trace, label ?? name);
            try
            {
                var key = parent != null ? parent.BindChild(ref path, owner, lease.Callback)
                    : global ? bindings.Bind(ref path, owner, lease.Callback)
                    : bindings.Bind(ref root, ref path, owner, lease.Callback);
                lease.Attach(key);
                return lease;
            }
            catch (Exception ex)
            {
                trace?.Add(name, "bind_failed", ex.GetType().Name);
                lease.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (!rootLive) return;
            rootLive = false;
            try { bindings.Remove(ref root); trace?.Add("probe_root", "remove", "completed"); }
            catch (Exception ex) { trace?.Add("probe_root", "cleanup_failed", ex.GetType().Name); throw; }
        }

        internal sealed class ValueLease : IDisposable
        {
            private readonly Bindings bindings;
            private Bindings.Key key;
            private bool live;
            private readonly BindingCallbackTrace notification;
            private readonly BindingTrace trace;
            private readonly string path;
            public string LastState { get; private set; }
            public Bindings.ValueChangedCallback Callback { get; }

            public ValueLease(Bindings bindings, BindingTrace trace, string path)
            {
                this.bindings = bindings;
                this.trace = trace;
                this.path = path;
                notification = new BindingCallbackTrace(trace, path);
                Callback = DelegateSupport.ConvertDelegate<Bindings.ValueChangedCallback>(
                    new Action<Bindings.Key, TypedValue>((ignored, value) => notification.Signal(value != null)));
            }

            public void Attach(Bindings.Key value)
            {
                key = value;
                live = key.IsValid();
                LastState = live ? "valid_key" : "invalid_key";
                trace?.Add(path, "bind", LastState);
                if (live) notification.Publish(); else notification.Close();
            }
            public TypedValue Get()
            {
                var value = GetRaw();
                return LastState == "value_present" ? value : null;
            }

            internal Bindings.Key BindChild(ref Il2CppSystem.ReadOnlySpan<char> path,
                Il2CppSystem.Object owner, Bindings.ValueChangedCallback callback)
            {
                if (!live || !key.IsValid()) throw new InvalidOperationException("parent_key_invalidated");
                return bindings.Bind(ref key, ref path, owner, callback);
            }

            public TypedValue GetRaw(bool record = true)
            {
                bool valid = live && key.IsValid();
                var value = valid ? bindings.Get(ref key) : null;
                LastState = BindingControl.Classify(valid, value != null, value != null && value.IsNull);
                if (record) trace?.Add(path, "get", LastState, value?.DataType?.FullName);
                return value;
            }
            public void Dispose()
            {
                notification.Close();
                if (!live) return;
                live = false;
                try { bindings.Unbind(ref key, Callback); trace?.Add(path, "unbind", "completed"); }
                catch (Exception ex) { trace?.Add(path, "cleanup_failed", ex.GetType().Name); throw; }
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

        public FmSource(Bindings bindings, PlayerReferenceLease reference, BindingTrace trace)
        {
            probe = new ProbeBindings(bindings, trace);
            try
            {
                var input = reference.Value;
                var payload = input.Get();
                string status = probe.SetChecked("person", input, value =>
                {
                    if (value == null || value.IsNull) return false;
                    if (Il2CppSystem.Object.ReferenceEquals(value, input)) return true;
                    var readback = value.Get();
                    return payload != null && readback != null &&
                        Il2CppSystem.Object.ReferenceEquals(payload, readback);
                });
                trace.Add("person", "input_check", status, input.DataType?.FullName);
                trace.Add("person", "input_payload_type", payload == null ? "managed_null" : "value_present",
                    payload?.GetIl2CppType()?.FullName);
                if (status != "readback_match") throw new BindingPublicationException(status);
            }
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
                if (value == null) return lease.LastState == "invalid_key"
                    ? new FieldRead("invalid_key") : FieldRead.FromValue(kind, null);
                if (kind == FieldKind.Date)
                {
                    var date = ProbeBindings.Date(value);
                    return date == null ? new FieldRead("invalid_value") : FieldRead.FromValue(kind, date);
                }
                return ReadNumber(value, kind);
            }

            public void Dispose() => lease.Dispose();
        }

        internal static FieldRead ReadNumber(TypedValue value, FieldKind kind)
        {
            var read = FmNumberDecoder.Read(value);
            if (read.Status == "managed_null" || read.Status == "typed_null") return FieldRead.FromValue(kind, null);
            if (read.Status != "decoded") return new FieldRead(read.Status);
            var number = read.Number;
            if (kind == FieldKind.Real || kind == FieldKind.SignedReal)
                return number.TryExactReal(out double real) ? FieldRead.FromValue(kind, real) : new FieldRead("precision_loss");
            if (kind == FieldKind.Id)
                return number.TryUid(out uint uid) && uid <= int.MaxValue
                    ? FieldRead.FromValue(kind, (long)uid) : new FieldRead("invalid_value");
            if (number.Value is long signed) return FieldRead.FromValue(kind, signed);
            if (number.Value is ulong unsigned && unsigned <= int.MaxValue)
                return FieldRead.FromValue(kind, (long)unsigned);
            return new FieldRead("invalid_value");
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
                if (value == null) return lease.LastState == "invalid_key" ? -2 : -1;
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
                if (!rows.ContainsKey(index)) rows.Add(index, item);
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
