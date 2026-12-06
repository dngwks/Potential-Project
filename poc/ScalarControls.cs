using System;
using SI.Bindable;
using SI.Core;

namespace PotentialProject.G1
{
    internal static class ScalarControls
    {
        public const int MaxFrames = 10;
        public const int MaxMs = 250;

        private static readonly (string Name, ScalarNumber Expected, Func<TypedValue> Create)[] Cases =
        {
            ("int32_731", ScalarNumber.Signed(731), () => TypedValue.Create(731)),
            ("int32_zero", ScalarNumber.Signed(0), () => TypedValue.Create(0)),
            ("int32_negative", ScalarNumber.Signed(-31), () => TypedValue.Create(-31)),
            ("uint32_boundary", ScalarNumber.Unsigned(2147483648U), () => TypedValue.Create(2147483648U)),
            ("int64_precision", ScalarNumber.Signed(9007199254740993L), () => TypedValue.Create(9007199254740993L)),
            ("uint64_precision", ScalarNumber.Unsigned(9223372036854775809UL), () => TypedValue.Create(9223372036854775809UL)),
            ("double_fraction", ScalarNumber.Floating(731.125), () => TypedValue.Create(731.125)),
            ("unsupported_string", null, () => TypedValue.Create("731"))
        };

        public static int Count => Cases.Length + 1;

        public static bool Run(int index, Bindings bindings, BindingTrace trace, Func<bool> continuous,
            ScalarControlResult result)
        {
            bool negative = index == Cases.Length;
            result.Case = negative ? "missing_path" : Cases[index].Name;
            TypedValue input = null;
            try
            {
                using (var probe = new ProbeBindings(bindings, trace))
                {
                    if (negative)
                    {
                        using (var missing = probe.Bind("controlMissing"))
                        {
                            var value = missing.GetRaw();
                            if (missing.LastState != "invalid_key") result.Relative = FmNumberDecoder.Read(value);
                            result.RelativeOutcome = missing.LastState;
                            return P0Policy.Missing(missing.LastState);
                        }
                    }

                    var control = Cases[index];
                    result.Expected = control.Expected;
                    string expectedOutcome = control.Expected == null ? "unsupported_type" : "value_match";
                    input = control.Create();
                    if (!probe.TrySetReadback("controlValue", input, out var returned))
                    {
                        result.DirectOutcome = "set_key_invalid";
                        return false;
                    }
                    result.Direct = FmNumberDecoder.Read(returned, inspectDisplay: true);
                    result.DirectOutcome = Compare(result.Direct, control.Expected);
                    if (result.DirectOutcome != expectedOutcome || !continuous()) return false;

                    using (var relative = probe.Bind("controlValue"))
                    {
                        var value = relative.GetRaw();
                        if (relative.LastState == "invalid_key")
                        {
                            result.RelativeOutcome = relative.LastState;
                            return false;
                        }
                        result.Relative = FmNumberDecoder.Read(value, inspectDisplay: true);
                        result.RelativeOutcome = Compare(result.Relative, control.Expected);
                        return result.RelativeOutcome == expectedOutcome;
                    }
                }
            }
            finally
            {
                // Keep the publication wrapper rooted through removal. Get results are borrowed,
                // and the engine's Set/Remove contract does not establish caller disposal rights.
                GC.KeepAlive(input);
            }
        }

        private static string Compare(ScalarRead read, ScalarNumber expected)
        {
            if (expected == null)
            {
                if (read.Status == "decoded") return "unexpected_numeric_value";
                return read.Status == "unsupported_type" && read.DeclaredType != "System.String"
                    ? "unexpected_control_type" : read.Status;
            }
            read.DisplayExpectedStatus = expected.CompareDisplay(read.Display);
            return read.Compare(expected);
        }
    }
}
