using System;
using Il2CppInterop.Runtime;
using SI.Core;

namespace PotentialProject.G1
{
    internal static class FmNumberDecoder
    {
        public static ScalarRead Read(TypedValue value, bool inspectDisplay = false)
        {
            var read = new ScalarRead { Status = "managed_null" };
            if (value == null) return read;
            try
            {
                read.WrapperType = value.GetIl2CppType()?.FullName;
                read.DeclaredType = value.DataType?.FullName;
                if (value.IsNull) { read.Status = "typed_null"; return read; }

                read.Status = "unsupported_type";
                if (read.DeclaredType == "SI.Core.DynamicNumber")
                    DecodeDynamic(value, read);
                else
                    DecodePrimitive(value, read);
            }
            catch (Exception ex)
            {
                read.Status = "conversion_failed";
                read.ErrorType = ex.GetType().Name;
            }
            if (inspectDisplay)
            {
                InspectPayload(value, read);
                try
                {
                    read.Display = value.AsString();
                    read.DisplayStatus = read.Number?.CompareDisplay(read.Display) ?? "raw_unavailable";
                }
                catch (Exception ex) { read.DisplayStatus = "display_failed:" + ex.GetType().Name; }
            }
            return read;
        }

        private static void InspectPayload(TypedValue value, ScalarRead read)
        {
            try
            {
                var payload = value.Get();
                read.PayloadType = payload?.GetIl2CppType()?.FullName;
                read.PayloadStatus = payload == null ? "managed_null" : "present";
            }
            catch (Exception ex) { read.PayloadStatus = "inspection_failed:" + ex.GetType().Name; }
        }

        private static void DecodeDynamic(TypedValue value, ScalarRead read)
        {
            var wrapper = value.TryCast<TypedValue<DynamicNumber>>();
            DynamicNumber number;
            if (wrapper != null)
            {
                read.Extraction = "TypedValue<DynamicNumber>.Value";
                number = wrapper.Value;
            }
            else
            {
                read.Extraction = "TypedValue.TryGet<DynamicNumber>";
                if (!value.TryGet<DynamicNumber>(out number))
                {
                    read.Status = "conversion_failed";
                    return;
                }
            }

            read.NumberKind = number.Kind.ToString();
            switch (number.Kind)
            {
                case DynamicNumber.NumberKind.SignedWhole:
                    Set(read, ScalarNumber.Signed(number.GetLong()));
                    break;
                case DynamicNumber.NumberKind.UnsignedWhole:
                    Set(read, ScalarNumber.Unsigned(number.GetULong()));
                    break;
                case DynamicNumber.NumberKind.FloatingPoint:
                    Set(read, ScalarNumber.Floating(number.GetDouble()));
                    break;
                case DynamicNumber.NumberKind.Invalid:
                    read.Status = "number_invalid";
                    break;
                default:
                    read.Status = "unsupported_number_kind";
                    break;
            }
        }

        private static void DecodePrimitive(TypedValue value, ScalarRead read)
        {
            switch (read.DeclaredType)
            {
                case "System.Byte": ReadPrimitive<byte>(value, read, n => ScalarNumber.Unsigned(n)); break;
                case "System.SByte": ReadPrimitive<sbyte>(value, read, n => ScalarNumber.Signed(n)); break;
                case "System.Int16": ReadPrimitive<short>(value, read, n => ScalarNumber.Signed(n)); break;
                case "System.UInt16": ReadPrimitive<ushort>(value, read, n => ScalarNumber.Unsigned(n)); break;
                case "System.Int32": ReadPrimitive<int>(value, read, n => ScalarNumber.Signed(n)); break;
                case "System.UInt32": ReadPrimitive<uint>(value, read, n => ScalarNumber.Unsigned(n)); break;
                case "System.Int64": ReadPrimitive<long>(value, read, ScalarNumber.Signed); break;
                case "System.UInt64": ReadPrimitive<ulong>(value, read, ScalarNumber.Unsigned); break;
                case "System.Single": ReadPrimitive<float>(value, read, n => ScalarNumber.Floating(n)); break;
                case "System.Double": ReadPrimitive<double>(value, read, ScalarNumber.Floating); break;
            }
        }

        private static void ReadPrimitive<T>(TypedValue value, ScalarRead read, Func<T, ScalarNumber> convert)
        {
            read.Extraction = "TypedValue.TryGet<" + typeof(T).Name + ">";
            if (value.TryGet<T>(out var number)) Set(read, convert(number));
            else read.Status = "conversion_failed";
        }

        private static void Set(ScalarRead read, ScalarNumber number)
        {
            read.Number = number;
            read.NumberKind = number?.Kind ?? read.NumberKind;
            read.Status = number == null ? "non_finite" : "decoded";
        }
    }
}
