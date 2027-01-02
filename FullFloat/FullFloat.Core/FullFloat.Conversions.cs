using System;
using System.Text;

namespace FullNumerics
{
    // Conversions (design §4, §5). In: exact and implicit from every integer type and FullInt
    // (precision: the larger of the default and the integer's bit length); exact and explicit
    // from double and float (decision F4, to be reconsidered). Out: to double and float, correctly
    // rounded, subnormals too.
    public readonly partial struct FullFloat
    {
        // ---- from integers ----

        private static FullFloat FromMagnitude(bool negative, ulong magnitude)
        {
            if (magnitude == 0) return default;
            int lz = FullHelper.LeadingZeroCount(magnitude);
            return new FullFloat(null, magnitude << lz, 0, 63 - lz, negative ? 1u : 0u);
        }

        private static FullFloat FromMagnitude(bool negative, ulong hi, ulong lo)
        {
            if (hi == 0) return FromMagnitude(negative, lo);
            int lz = FullHelper.LeadingZeroCount(hi);
            if (lz != 0) { hi = (hi << lz) | (lo >> (64 - lz)); lo <<= lz; }
            return new FullFloat(null, hi, lo, 127 - lz, negative ? 1u : 0u);
        }

        public static implicit operator FullFloat(sbyte value) => (long)value;
        public static implicit operator FullFloat(byte value) => FromMagnitude(false, value);
        public static implicit operator FullFloat(short value) => (long)value;
        public static implicit operator FullFloat(ushort value) => FromMagnitude(false, value);
        public static implicit operator FullFloat(int value) => (long)value;
        public static implicit operator FullFloat(uint value) => FromMagnitude(false, value);
        public static implicit operator FullFloat(long value) =>
            value < 0 ? FromMagnitude(true, (ulong)(-(value + 1)) + 1) : FromMagnitude(false, (ulong)value);
        public static implicit operator FullFloat(ulong value) => FromMagnitude(false, value);

#if NET8_0_OR_GREATER
        public static implicit operator FullFloat(Int128 value)
        {
            bool negative = Int128.IsNegative(value);
            UInt128 m = negative ? (UInt128)(-(value + 1)) + 1 : (UInt128)value;
            return FromMagnitude(negative, (ulong)(m >> 64), (ulong)m);
        }

        public static implicit operator FullFloat(UInt128 value) => FromMagnitude(false, (ulong)(value >> 64), (ulong)value);
#endif

        /// <summary>
        /// Exact: every bit is kept, the precision is the larger of the default and the integer's bit
        /// length. OverflowException when that is beyond <see cref="MaxPrecision"/>.
        /// </summary>
        public static implicit operator FullFloat(FullInt value)
        {
            if (value is null) throw new ArgumentNullException(nameof(value));
            if (value.IsZero) return default;
            bool negative = value.IsNegative;
            FullInt m = negative ? -value : value;          // the magnitude: GetBitLength of a negative value is two's complement
            long len = m.GetBitLength();
            if (len > MaxBits) throw new OverflowException("The integer is longer than FullFloat.MaxPrecision.");
            return Build(negative, Normalize(m), len - 1, len > D ? (int)len : D);
        }

        // ---- from double and float: the exact value, at the default precision ----

        public static explicit operator FullFloat(double value) => FromDouble(value);
        public static explicit operator FullFloat(float value) => FromDouble(value);

        /// <summary>The exact value of the double (0.1 gives the double nearest to 0.1, not one tenth), at the default precision.</summary>
        public static FullFloat FromDouble(double value)
        {
            long raw = BitConverter.DoubleToInt64Bits(value);
            bool negative = raw < 0;
            int biased = (int)((raw >> 52) & 0x7FF);
            ulong fraction = (ulong)raw & ((1UL << 52) - 1);
            if (biased == 0x7FF) return fraction != 0 ? NaN : MakeInfinity(negative, D);
            if (biased == 0)
            {
                if (fraction == 0) return MakeZero(negative, D);
                int lz = FullHelper.LeadingZeroCount(fraction);                 // a subnormal: fraction · 2^-1074
                return new FullFloat(null, fraction << lz, 0, 63 - lz - 1074, negative ? 1u : 0u);
            }
            return new FullFloat(null, (fraction | (1UL << 52)) << 11, 0, biased - 1023, negative ? 1u : 0u);
        }

        /// <summary>The double rounded to <paramref name="bits"/> (exact from 53 bits up), at that precision.</summary>
        public static FullFloat FromDouble(double value, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            FullFloat x = FromDouble(value);
            return x.RoundTo(x.Negative, bits, mode);
        }

        // ---- to integers: truncated toward zero; OverflowException for NaN, ∞ and a value out of the
        //      target's range, as FullInt and FullDecimal (without these operators a cast compiles
        //      through double and loses bits silently) ----

        private static OverflowException IntegerOverflow() =>
            new OverflowException("FullFloat: the value is out of the target type's range (or NaN, or infinite).");

        // the integer part of the magnitude in two words; false when it needs more than 128 bits
        private bool TruncatedMagnitude(out ulong hi, out ulong lo)
        {
            if (IsNaNValue || IsInfinityValue) throw IntegerOverflow();
            hi = 0; lo = 0;
            if (IsZeroValue || _exp < 0) return true;
            if (_exp > 127) return false;
            ulong w0 = Word(0), w1 = WordCount > 1 ? Word(1) : 0;
            int shift = 127 - _exp;                     // (w0:w1) >> shift
            if (shift >= 64) lo = w0 >> (shift - 64);
            else if (shift == 0) { hi = w0; lo = w1; }
            else { hi = w0 >> shift; lo = (w0 << (64 - shift)) | (w1 >> shift); }
            return true;
        }

        private long ToSigned(long min, long max)
        {
            if (!TruncatedMagnitude(out ulong hi, out ulong lo) || hi != 0) throw IntegerOverflow();
            if (Negative)
            {
                if (lo > (ulong)(-(min + 1)) + 1) throw IntegerOverflow();
                return (long)(0 - lo);
            }
            if (lo > (ulong)max) throw IntegerOverflow();
            return (long)lo;
        }

        private ulong ToUnsigned(ulong max)
        {
            if (!TruncatedMagnitude(out ulong hi, out ulong lo) || hi != 0 || lo > max || (Negative && lo != 0)) throw IntegerOverflow();
            return lo;
        }

        public static explicit operator sbyte(FullFloat value) => (sbyte)value.ToSigned(sbyte.MinValue, sbyte.MaxValue);
        public static explicit operator byte(FullFloat value) => (byte)value.ToUnsigned(byte.MaxValue);
        public static explicit operator short(FullFloat value) => (short)value.ToSigned(short.MinValue, short.MaxValue);
        public static explicit operator ushort(FullFloat value) => (ushort)value.ToUnsigned(ushort.MaxValue);
        public static explicit operator char(FullFloat value) => (char)value.ToUnsigned(char.MaxValue);
        public static explicit operator int(FullFloat value) => (int)value.ToSigned(int.MinValue, int.MaxValue);
        public static explicit operator uint(FullFloat value) => (uint)value.ToUnsigned(uint.MaxValue);
        public static explicit operator long(FullFloat value) => value.ToSigned(long.MinValue, long.MaxValue);
        public static explicit operator ulong(FullFloat value) => value.ToUnsigned(ulong.MaxValue);
        public static explicit operator nint(FullFloat value) =>
            (nint)value.ToSigned(IntPtr.Size == 8 ? long.MinValue : int.MinValue, IntPtr.Size == 8 ? long.MaxValue : int.MaxValue);
        public static explicit operator nuint(FullFloat value) =>
            (nuint)value.ToUnsigned(IntPtr.Size == 8 ? ulong.MaxValue : uint.MaxValue);

#if NET8_0_OR_GREATER
        public static explicit operator Int128(FullFloat value)
        {
            if (!value.TruncatedMagnitude(out ulong hi, out ulong lo)) throw IntegerOverflow();
            UInt128 m = new UInt128(hi, lo);
            UInt128 top = (UInt128)1 << 127;
            if (value.Negative)
            {
                if (m > top) throw IntegerOverflow();
                return m == top ? Int128.MinValue : -(Int128)m;
            }
            if (m >= top) throw IntegerOverflow();
            return (Int128)m;
        }

        public static explicit operator UInt128(FullFloat value)
        {
            if (!value.TruncatedMagnitude(out ulong hi, out ulong lo) || (value.Negative && (hi | lo) != 0)) throw IntegerOverflow();
            return new UInt128(hi, lo);
        }
#endif

        /// <summary>The integer part (truncated toward zero), every bit of it. OverflowException for NaN and ∞.</summary>
        public static explicit operator FullInt(FullFloat value)
        {
            if (value.IsNaNValue || value.IsInfinityValue) throw IntegerOverflow();
            if (value.IsZeroValue || value._exp < 0) return new FullInt(0);
            FullInt m = value.Magnitude(out long e);
            m = e >= 0 ? m << checked((int)e) : m >> checked((int)-e);
            return value.Negative ? -m : m;
        }

        // ---- to double and float ----

        public static explicit operator double(FullFloat value)
        {
            ulong raw = value.ToIeee(52, 1023);
            return BitConverter.Int64BitsToDouble((long)(raw | (value.Negative ? 1UL << 63 : 0)));
        }

        public static explicit operator float(FullFloat value)
        {
            uint raw = (uint)value.ToIeee(23, 127) | (value.Negative ? 1u << 31 : 0);
            unsafe { return *(float*)&raw; }
        }

        // The magnitude rounded half-even into an IEEE binary format of fractionBits and the bias
        // (the sign bit is the caller's): one rounding, at the last bit the format keeps for this
        // magnitude, so subnormals are right too. NaN gives the quiet NaN.
        private ulong ToIeee(int fractionBits, int bias)
        {
            ulong infinity = (2UL * (ulong)bias + 1) << fractionBits;
            if (IsSpecial)
                return _lo == TagZero ? 0 : _lo == TagInfinity ? infinity : infinity | (1UL << (fractionBits - 1));
            int minNormal = 1 - bias, minSub = minNormal - fractionBits;
            if (_exp > bias) return infinity;
            if (_exp < minSub - 1) return 0;                        // below half the smallest subnormal
            long last = Math.Max((long)_exp - fractionBits, minSub);   // the exponent of the last kept bit
            FullInt m = Magnitude(out long e);
            FullInt q = last > e ? FullInt.DivideByPow2(m, checked((int)(last - e)), RoundingMode.HalfEven) : m << (int)(e - last);
            ulong r = (ulong)q;                                     // at most 2^(fractionBits + 1)
            if (r == 0) return 0;
            int len = 64 - FullHelper.LeadingZeroCount(r);
            long top = len - 1 + last;
            if (top > bias) return infinity;
            if (top < minNormal) return r;                          // a subnormal: the fraction alone
            // a normal number: len is fractionBits + 1, or + 2 after a carry (then r is a power of two)
            ulong fraction = len > fractionBits + 1 ? 0 : (r << (fractionBits + 1 - len)) & ((1UL << fractionBits) - 1);
            return ((ulong)(top + bias) << fractionBits) | fraction;
        }

        // ---- text: provisional (stage 4 brings the decimal forms and Parse) ----

        /// <summary>
        /// Provisional: the exact value in the hexadecimal form of C's %a, "-0x1.8p+1". The decimal
        /// forms and Parse come in stage 4.
        /// </summary>
        public override string ToString()
        {
            if (IsSpecial)
            {
                if (_lo == TagZero) return Negative ? "-0" : "0";
                if (_lo == TagInfinity) return Negative ? "-Infinity" : "Infinity";
                return "NaN";
            }
            var sb = new StringBuilder();
            if (Negative) sb.Append('-');
            sb.Append("0x1");
            // the bits after the leading one, four at a time
            int k = WordCount;
            long bitCount = 64L * k - 1;
            int digits = (int)((bitCount + 3) / 4);
            int lastNonZero = -1;
            var hex = new char[digits];
            for (int d = 0; d < digits; d++)
            {
                int v = 0;
                for (int j = 0; j < 4; j++)
                {
                    long bit = 1 + 4L * d + j;                      // 0 is the leading one
                    int w = (int)(bit >> 6);
                    v = (v << 1) | (w < k ? (int)((Word(w) >> (63 - (int)(bit & 63))) & 1) : 0);
                }
                hex[d] = "0123456789abcdef"[v];
                if (v != 0) lastNonZero = d;
            }
            if (lastNonZero >= 0) sb.Append('.').Append(hex, 0, lastNonZero + 1);
            sb.Append('p').Append(_exp >= 0 ? "+" : "").Append(_exp);
            return sb.ToString();
        }

        // cheap on purpose: a watch window must never start a long decimal conversion (design §3.2)
        private string DebugText
        {
            get
            {
                string s = ToString();
                if (s.Length > 60) s = s.Substring(0, 40) + "…" + s.Substring(s.Length - 16);
                return s + " (" + Precision + " bits)";
            }
        }
    }
}
