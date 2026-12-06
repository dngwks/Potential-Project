using System;
using System.Globalization;

namespace PotentialProject.G1
{
    internal sealed class ScalarNumber
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        public string Kind { get; }
        public string ExactValue { get; }
        internal object Value { get; }

        private ScalarNumber(string kind, object value, string exact)
        {
            Kind = kind;
            Value = value;
            ExactValue = exact;
        }

        public static ScalarNumber Signed(long value) => new ScalarNumber("SignedWhole", value, value.ToString(Invariant));
        public static ScalarNumber Unsigned(ulong value) => new ScalarNumber("UnsignedWhole", value, value.ToString(Invariant));
        public static ScalarNumber Floating(double value) => double.IsFinite(value)
            ? new ScalarNumber("FloatingPoint", value, value.ToString("R", Invariant)) : null;

        public bool Matches(ScalarNumber other) => other != null && Kind == other.Kind &&
            (Value is double real ? BitConverter.DoubleToInt64Bits(real) ==
                BitConverter.DoubleToInt64Bits((double)other.Value) : Value.Equals(other.Value));

        public string CompareDisplay(string display)
        {
            if (string.IsNullOrWhiteSpace(display)) return "display_missing";
            object parsed;
            switch (Value)
            {
                case long _:
                    if (!long.TryParse(display, NumberStyles.Integer, Invariant, out long signed)) return "display_unparsed";
                    parsed = signed;
                    break;
                case ulong _:
                    if (!ulong.TryParse(display, NumberStyles.Integer, Invariant, out ulong unsigned)) return "display_unparsed";
                    parsed = unsigned;
                    break;
                default:
                    if (!double.TryParse(display, NumberStyles.Float, Invariant, out double real) || !double.IsFinite(real))
                        return "display_unparsed";
                    parsed = real;
                    break;
            }
            return Value.Equals(parsed) ? "display_match" : "display_mismatch";
        }

        public bool TryUid(out uint uid)
        {
            uid = 0;
            if (Value is long signed && signed > 0 && signed <= uint.MaxValue) uid = (uint)signed;
            if (Value is ulong unsigned && unsigned > 0 && unsigned <= uint.MaxValue) uid = (uint)unsigned;
            return uid != 0;
        }

        public static bool SupportsInt32Constructor(uint uid) => uid > 0 && uid <= int.MaxValue;

        public bool TryExactReal(out double value)
        {
            value = Convert.ToDouble(Value, Invariant);
            return Value is long signed ? value < 9223372036854775808d && (long)value == signed :
                !(Value is ulong unsigned) || (value < 18446744073709551616d && (ulong)value == unsigned);
        }
    }

    internal sealed class ScalarRead
    {
        public string Status { get; set; }
        public string DeclaredType { get; set; }
        public string WrapperType { get; set; }
        public string PayloadType { get; set; }
        public string PayloadStatus { get; set; }
        public string NumberKind { get; set; }
        public ScalarNumber Number { get; set; }
        public string Extraction { get; set; }
        public string ErrorType { get; set; }
        public string Display { get; set; }
        public string DisplayStatus { get; set; }
        public string DisplayExpectedStatus { get; set; }

        public string Compare(ScalarNumber expected)
        {
            if (Status != "decoded") return Status;
            if (Number.Kind != expected.Kind) return "number_kind_mismatch";
            return expected.Matches(Number) ? "value_match" : "value_mismatch";
        }
    }

    internal static class P0Policy
    {
        public static bool Allows(string track) => track == "P0";
        public static bool Missing(string state) => state == "invalid_key" || state == "managed_null" || state == "typed_null";
    }

    internal sealed class ScalarControlResult
    {
        public string Case { get; set; }
        public ScalarNumber Expected { get; set; }
        public ScalarRead Direct { get; set; }
        public ScalarRead Relative { get; set; }
        public string DirectOutcome { get; set; }
        public string RelativeOutcome { get; set; }
        public double ElapsedMs { get; set; }
    }
}
