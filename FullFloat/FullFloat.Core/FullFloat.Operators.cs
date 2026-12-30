using System;

namespace FullNumerics
{
    // The mixed operators (design §5; the list follows from the compile-only matrix in the tests).
    //
    // Arithmetic: an integer or a decimal operand is exact and does not bring a precision; the
    // result has the precision of the FullFloat operand and is rounded once. A decimal operand is
    // its exact decimal value (x * 0.1m is one tenth of x, correctly rounded at any precision).
    // There is no arithmetic with double: the conversion from it is explicit (decision F4).
    //
    // Comparisons: exact, nothing is rounded. Those with long and ulong exist so that `x < 1`
    // has one best overload beside the double and decimal ones.
    public readonly partial struct FullFloat
    {
        // ---- uint: with Int128 and UInt128 overloads present, a uint operand has no best one without it ----

        public static FullFloat operator +(FullFloat a, uint b) => AddCore(a, b, false, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator +(uint a, FullFloat b) => AddCore(a, b, false, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, uint b) => AddCore(a, b, true, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(uint a, FullFloat b) => AddCore(a, b, true, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, uint b) => MultiplyCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(uint a, FullFloat b) => MultiplyCore(a, b, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, uint b) => DivideCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(uint a, FullFloat b) => DivideCore(a, b, b.Precision, RoundingMode.HalfEven);

#if NET8_0_OR_GREATER
        public static FullFloat operator +(FullFloat a, Int128 b) => AddCore(a, b, false, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator +(Int128 a, FullFloat b) => AddCore(a, b, false, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, Int128 b) => AddCore(a, b, true, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(Int128 a, FullFloat b) => AddCore(a, b, true, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, Int128 b) => MultiplyCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(Int128 a, FullFloat b) => MultiplyCore(a, b, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, Int128 b) => DivideCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(Int128 a, FullFloat b) => DivideCore(a, b, b.Precision, RoundingMode.HalfEven);

        public static FullFloat operator +(FullFloat a, UInt128 b) => AddCore(a, b, false, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator +(UInt128 a, FullFloat b) => AddCore(a, b, false, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, UInt128 b) => AddCore(a, b, true, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(UInt128 a, FullFloat b) => AddCore(a, b, true, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, UInt128 b) => MultiplyCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(UInt128 a, FullFloat b) => MultiplyCore(a, b, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, UInt128 b) => DivideCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(UInt128 a, FullFloat b) => DivideCore(a, b, b.Precision, RoundingMode.HalfEven);
#endif

        // ---- decimal: the exact value m / 10^s ----

        private static FullInt DecimalParts(decimal value, out int scale, out bool negative)
        {
            int[] b = decimal.GetBits(value);
            // a decimal zero is +0 whatever its sign bit: decimal hides that bit (-0.0m == 0m, and it appears
            // by itself, Math.Round(-0.4m)), so it must not decide between +∞ and -∞ in x / d
            negative = b[3] < 0 && (b[0] | b[1] | b[2]) != 0;
            scale = (b[3] >> 16) & 0xFF;
            Span<ulong> w = stackalloc ulong[2];
            w[0] = (uint)b[2];
            w[1] = ((ulong)(uint)b[1] << 32) | (uint)b[0];
            return FullInt.FromWords(w, WordOrder.MostSignificantFirst);
        }

        private static FullInt Pow5(int scale) => FullInt.Pow(new FullInt(5), scale);

        // a value of the decimal's sign for the rules of the special values: ±0 or ±1
        private static FullFloat StandIn(bool zero, bool negative) =>
            zero ? MakeZero(negative, D) : negative ? NegativeOne : One;

        /// <summary>The decimal value rounded to <paramref name="bits"/>: 0.1m gives the nearest to one tenth.</summary>
        public static FullFloat FromDecimal(decimal value, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            FullInt m = DecimalParts(value, out int scale, out bool negative);
            if (m.IsZero) return MakeZero(negative, bits);
            return QuotientExact(negative, m, -scale, Pow5(scale), bits, mode);
        }

        // ±x ± m/10^s (the signs given), one rounding
        private static FullFloat AddDecimal(bool nx, in FullFloat x, bool flipDecimal, decimal value, int bits, RoundingMode mode)
        {
            FullInt m = DecimalParts(value, out int scale, out bool nd);
            nd ^= flipDecimal;
            if (x.IsNaNValue) return MakeNaN(bits);
            if (x.IsInfinityValue) return MakeInfinity(nx, bits);
            if (m.IsZero)
                return x.IsZeroValue ? MakeZero(ZeroSumSign(nx, nd, mode), bits) : x.RoundTo(nx, bits, mode);
            FullInt five = Pow5(scale);
            if (x.IsZeroValue) return QuotientExact(nd, m, -scale, five, bits, mode);
            // x + m/10^s = (ix·5^s·2^(ex+s) + m) / 5^s · 2^-s. The division by 5^s (below 2^66) moves
            // the rounding position: the sum is kept exact for that many bits more
            FullInt ix = x.Magnitude(out long ex);
            if (!ExactSum(nx, ix * five, ex + scale, nd, m, 0, bits + 70, out bool negative, out FullInt sum, out long e))
                return MakeZero(ZeroSumSign(nx, nd, mode), bits);
            return QuotientExact(negative, sum, e - scale, five, bits, mode);
        }

        private static FullFloat MultiplyDecimal(in FullFloat x, decimal value, int bits, RoundingMode mode)
        {
            FullInt m = DecimalParts(value, out int scale, out bool nd);
            if (x.IsSpecial || m.IsZero) return MultiplyCore(x, StandIn(m.IsZero, nd), bits, mode);
            FullInt ix = x.Magnitude(out long ex);
            return QuotientExact(x.Negative ^ nd, ix * m, ex - scale, Pow5(scale), bits, mode);
        }

        // x / d, or d / x when inverse
        private static FullFloat DivideDecimal(in FullFloat x, decimal value, bool inverse, int bits, RoundingMode mode)
        {
            FullInt m = DecimalParts(value, out int scale, out bool nd);
            if (x.IsSpecial || m.IsZero)
                return inverse ? DivideCore(StandIn(m.IsZero, nd), x, bits, mode) : DivideCore(x, StandIn(m.IsZero, nd), bits, mode);
            FullInt ix = x.Magnitude(out long ex);
            return inverse
                ? QuotientExact(x.Negative ^ nd, m, -ex - scale, ix * Pow5(scale), bits, mode)
                : QuotientExact(x.Negative ^ nd, ix * Pow5(scale), ex + scale, m, bits, mode);
        }

        public static FullFloat operator +(FullFloat a, decimal b) => AddDecimal(a.Negative, a, false, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator +(decimal a, FullFloat b) => AddDecimal(b.Negative, b, false, a, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, decimal b) => AddDecimal(a.Negative, a, true, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(decimal a, FullFloat b) => AddDecimal(!b.Negative, b, false, a, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, decimal b) => MultiplyDecimal(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(decimal a, FullFloat b) => MultiplyDecimal(b, a, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, decimal b) => DivideDecimal(a, b, false, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(decimal a, FullFloat b) => DivideDecimal(b, a, true, b.Precision, RoundingMode.HalfEven);

        // ---- comparisons: -1, 0, 1, or Unordered when a NaN takes part ----

        private const int Unordered = 2;

        private static int Order(in FullFloat a, in FullFloat b) =>
            a.IsNaNValue || b.IsNaNValue ? Unordered : CompareOrdered(a, b);

        // x against the exact decimal value
        private static int Order(in FullFloat x, decimal value)
        {
            if (x.IsNaNValue) return Unordered;
            FullInt m = DecimalParts(value, out int scale, out bool nd);
            int sx = x.IsZeroValue ? 0 : x.Negative ? -1 : 1;
            int sd = m.IsZero ? 0 : nd ? -1 : 1;
            if (sx != sd) return sx < sd ? -1 : 1;
            if (sx == 0) return 0;
            int c;
            // a non-zero decimal is in [10^-28, 2^96): outside (2^-94, 2^97) the exponent decides
            if (x.IsInfinityValue || x._exp >= 97) c = 1;
            else if (x._exp < -94) c = -1;
            else
            {
                // |x| ? m / 10^s  as  ix·5^s·2^(ex+s) ? m
                FullInt left = x.Magnitude(out long ex) * Pow5(scale);
                long t = ex + scale;
                c = t >= 0 ? (left << (int)t).CompareTo(m) : left.CompareTo(m << (int)-t);
                c = c < 0 ? -1 : c > 0 ? 1 : 0;
            }
            return sx > 0 ? c : -c;
        }

        private static int Flip(int order) => order == Unordered ? Unordered : -order;


        public static bool operator ==(FullFloat a, long b) => Order(a, (FullFloat)b) == 0;
        public static bool operator ==(long a, FullFloat b) => Order((FullFloat)a, b) == 0;
        public static bool operator !=(FullFloat a, long b) => Order(a, (FullFloat)b) != 0;
        public static bool operator !=(long a, FullFloat b) => Order((FullFloat)a, b) != 0;
        public static bool operator <(FullFloat a, long b) => Order(a, (FullFloat)b) == -1;
        public static bool operator <(long a, FullFloat b) => Order((FullFloat)a, b) == -1;
        public static bool operator >(FullFloat a, long b) => Order(a, (FullFloat)b) == 1;
        public static bool operator >(long a, FullFloat b) => Order((FullFloat)a, b) == 1;
        public static bool operator <=(FullFloat a, long b) => (uint)(Order(a, (FullFloat)b) + 1) <= 1;
        public static bool operator <=(long a, FullFloat b) => (uint)(Order((FullFloat)a, b) + 1) <= 1;
        public static bool operator >=(FullFloat a, long b) => (uint)Order(a, (FullFloat)b) <= 1;
        public static bool operator >=(long a, FullFloat b) => (uint)Order((FullFloat)a, b) <= 1;

        public static bool operator ==(FullFloat a, ulong b) => Order(a, (FullFloat)b) == 0;
        public static bool operator ==(ulong a, FullFloat b) => Order((FullFloat)a, b) == 0;
        public static bool operator !=(FullFloat a, ulong b) => Order(a, (FullFloat)b) != 0;
        public static bool operator !=(ulong a, FullFloat b) => Order((FullFloat)a, b) != 0;
        public static bool operator <(FullFloat a, ulong b) => Order(a, (FullFloat)b) == -1;
        public static bool operator <(ulong a, FullFloat b) => Order((FullFloat)a, b) == -1;
        public static bool operator >(FullFloat a, ulong b) => Order(a, (FullFloat)b) == 1;
        public static bool operator >(ulong a, FullFloat b) => Order((FullFloat)a, b) == 1;
        public static bool operator <=(FullFloat a, ulong b) => (uint)(Order(a, (FullFloat)b) + 1) <= 1;
        public static bool operator <=(ulong a, FullFloat b) => (uint)(Order((FullFloat)a, b) + 1) <= 1;
        public static bool operator >=(FullFloat a, ulong b) => (uint)Order(a, (FullFloat)b) <= 1;
        public static bool operator >=(ulong a, FullFloat b) => (uint)Order((FullFloat)a, b) <= 1;

        // exact: the double is not rounded, a NaN on either side compares as in double

        public static bool operator ==(FullFloat a, double b) => Order(a, FromDouble(b)) == 0;
        public static bool operator ==(double a, FullFloat b) => Order(FromDouble(a), b) == 0;
        public static bool operator !=(FullFloat a, double b) => Order(a, FromDouble(b)) != 0;
        public static bool operator !=(double a, FullFloat b) => Order(FromDouble(a), b) != 0;
        public static bool operator <(FullFloat a, double b) => Order(a, FromDouble(b)) == -1;
        public static bool operator <(double a, FullFloat b) => Order(FromDouble(a), b) == -1;
        public static bool operator >(FullFloat a, double b) => Order(a, FromDouble(b)) == 1;
        public static bool operator >(double a, FullFloat b) => Order(FromDouble(a), b) == 1;
        public static bool operator <=(FullFloat a, double b) => (uint)(Order(a, FromDouble(b)) + 1) <= 1;
        public static bool operator <=(double a, FullFloat b) => (uint)(Order(FromDouble(a), b) + 1) <= 1;
        public static bool operator >=(FullFloat a, double b) => (uint)Order(a, FromDouble(b)) <= 1;
        public static bool operator >=(double a, FullFloat b) => (uint)Order(FromDouble(a), b) <= 1;

        public static bool operator ==(FullFloat a, decimal b) => Order(a, b) == 0;
        public static bool operator ==(decimal a, FullFloat b) => Flip(Order(b, a)) == 0;
        public static bool operator !=(FullFloat a, decimal b) => Order(a, b) != 0;
        public static bool operator !=(decimal a, FullFloat b) => Flip(Order(b, a)) != 0;
        public static bool operator <(FullFloat a, decimal b) => Order(a, b) == -1;
        public static bool operator <(decimal a, FullFloat b) => Flip(Order(b, a)) == -1;
        public static bool operator >(FullFloat a, decimal b) => Order(a, b) == 1;
        public static bool operator >(decimal a, FullFloat b) => Flip(Order(b, a)) == 1;
        public static bool operator <=(FullFloat a, decimal b) => (uint)(Order(a, b) + 1) <= 1;
        public static bool operator <=(decimal a, FullFloat b) => (uint)(Flip(Order(b, a)) + 1) <= 1;
        public static bool operator >=(FullFloat a, decimal b) => (uint)Order(a, b) <= 1;
        public static bool operator >=(decimal a, FullFloat b) => (uint)Flip(Order(b, a)) <= 1;
    }
}
