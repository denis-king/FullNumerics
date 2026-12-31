using System;

namespace FullNumerics
{
    // The arithmetic of stage 1. The special values follow IEEE 754. Operands of one or two words
    // with a result of at most 128 bits go to the compact path (FullFloat.Compact.cs); everything
    // else takes the slow reference: the exact result as an integer × 2^e on FullInt's public
    // operations (a quotient and a root with a sticky bit from the remainder), rounded once in
    // FromExact. The reference covers every case, so the compact path is tested against it.
    public readonly partial struct FullFloat
    {
        // ---- addition, subtraction ----

        public static FullFloat Add(FullFloat left, FullFloat right) => AddCore(left, right, false, ResultPrecision(left, right), RoundingMode.HalfEven);

        public static FullFloat Add(FullFloat left, FullFloat right, RoundingMode mode)
        {
            CheckMode(mode);
            return AddCore(left, right, false, ResultPrecision(left, right), mode);
        }

        public static FullFloat Add(FullFloat left, FullFloat right, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            return AddCore(left, right, false, bits, mode);
        }

        public static FullFloat Subtract(FullFloat left, FullFloat right) => AddCore(left, right, true, ResultPrecision(left, right), RoundingMode.HalfEven);

        public static FullFloat Subtract(FullFloat left, FullFloat right, RoundingMode mode)
        {
            CheckMode(mode);
            return AddCore(left, right, true, ResultPrecision(left, right), mode);
        }

        public static FullFloat Subtract(FullFloat left, FullFloat right, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            return AddCore(left, right, true, bits, mode);
        }

        // a + b, or a - b when negateB
        private static FullFloat AddCore(in FullFloat a, in FullFloat b, bool negateB, int bits, RoundingMode mode)
        {
            bool na = a.Negative, nb = b.Negative ^ negateB;
            if (a.IsSpecial || b.IsSpecial)
            {
                if (a.IsNaNValue || b.IsNaNValue) return MakeNaN(bits);
                if (a.IsInfinityValue)
                    return b.IsInfinityValue && na != nb ? MakeNaN(bits) : MakeInfinity(na, bits);
                if (b.IsInfinityValue) return MakeInfinity(nb, bits);
                if (a.IsZeroValue && b.IsZeroValue) return MakeZero(ZeroSumSign(na, nb, mode), bits);
                return a.IsZeroValue ? b.RoundTo(nb, bits, mode) : a.RoundTo(na, bits, mode);
            }
            if (IsCompactCase(a, b, bits)) return AddCompact(na, a, nb, b, bits, mode);
            FullInt ia = a.Magnitude(out long ea), ib = b.Magnitude(out long eb);
            return SumExact(na, ia, ea, nb, ib, eb, bits, mode);
        }

        // the sign of an exact zero sum: that of the terms when they agree, else + (- when rounding toward -∞)
        private static bool ZeroSumSign(bool na, bool nb, RoundingMode mode) =>
            na == nb ? na : mode == RoundingMode.Floor;

        // ±ia·2^ea ± ib·2^eb rounded once; ia, ib > 0 (ia may be an unnormalized product: the fused multiply-add)
        private static FullFloat SumExact(bool na, FullInt ia, long ea, bool nb, FullInt ib, long eb, int bits, RoundingMode mode)
        {
            if (!ExactSum(na, ia, ea, nb, ib, eb, bits, out bool negative, out FullInt sum, out long e))
                return MakeZero(ZeroSumSign(na, nb, mode), bits);
            return FromExact(negative, sum, e, false, bits, mode);
        }

        // ±ia·2^ea ± ib·2^eb as ±sum·2^e, exact for every rounding to `bits` (a far smaller term is
        // replaced by one that rounds alike); false for an exact zero
        private static bool ExactSum(bool na, FullInt ia, long ea, bool nb, FullInt ib, long eb, int bits, out bool negative, out FullInt sum, out long e)
        {
            long topA = ia.GetBitLength() - 1 + ea, topB = ib.GetBitLength() - 1 + eb;
            if (topB > topA)
            {
                (na, nb) = (nb, na); (ia, ib) = (ib, ia); (ea, eb) = (eb, ea); (topA, topB) = (topB, topA);
            }
            // A far smaller term cannot be added exactly (the exponents may differ by 2^31) and need not be:
            // a and every rounding boundary near it (the numbers of the precision and the midpoints between
            // them, also just below a power of two) are multiples of unit, so all that is strictly between
            // a and a ± unit rounds alike. Below unit, b is replaced by half of unit with its sign.
            long unit = Math.Min(ea, topA - bits - 1);
            if (topB < unit)
            {
                ib = FullInt.One; eb = unit - 1;
            }
            e = Math.Min(ea, eb);
            FullInt x = ia << checked((int)(ea - e)), y = ib << checked((int)(eb - e));
            sum = (na ? -x : x) + (nb ? -y : y);
            negative = sum.IsNegative;
            if (negative) sum = -sum;
            return !sum.IsZero;
        }

        // ±(numerator·2^e / denominator) rounded once: the quotient with at least bits + 2 bits, the
        // remainder as the sticky bit. numerator, denominator > 0
        private static FullFloat QuotientExact(bool negative, FullInt numerator, long e, FullInt denominator, int bits, RoundingMode mode)
        {
            long shift = Math.Max(0, bits + 2L + denominator.GetBitLength() - numerator.GetBitLength());
            var (q, r) = FullInt.DivRem(numerator << checked((int)shift), denominator);
            return FromExact(negative, q, e - shift, !r.IsZero, bits, mode);
        }

        // ---- multiplication ----

        public static FullFloat Multiply(FullFloat left, FullFloat right) => MultiplyCore(left, right, ResultPrecision(left, right), RoundingMode.HalfEven);

        public static FullFloat Multiply(FullFloat left, FullFloat right, RoundingMode mode)
        {
            CheckMode(mode);
            return MultiplyCore(left, right, ResultPrecision(left, right), mode);
        }

        public static FullFloat Multiply(FullFloat left, FullFloat right, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            return MultiplyCore(left, right, bits, mode);
        }

        private static FullFloat MultiplyCore(in FullFloat a, in FullFloat b, int bits, RoundingMode mode)
        {
            bool negative = a.Negative ^ b.Negative;
            if (a.IsSpecial || b.IsSpecial)
            {
                if (a.IsNaNValue || b.IsNaNValue) return MakeNaN(bits);
                if (a.IsInfinityValue || b.IsInfinityValue)
                    return a.IsZeroValue || b.IsZeroValue ? MakeNaN(bits) : MakeInfinity(negative, bits);
                return MakeZero(negative, bits);
            }
            if (IsCompactCase(a, b, bits)) return MultiplyCompact(a, b, bits, mode);
            FullInt ia = a.Magnitude(out long ea), ib = b.Magnitude(out long eb);
            return FromExact(negative, ia * ib, ea + eb, false, bits, mode);
        }

        // ---- division ----

        public static FullFloat Divide(FullFloat left, FullFloat right) => DivideCore(left, right, ResultPrecision(left, right), RoundingMode.HalfEven);

        public static FullFloat Divide(FullFloat left, FullFloat right, RoundingMode mode)
        {
            CheckMode(mode);
            return DivideCore(left, right, ResultPrecision(left, right), mode);
        }

        public static FullFloat Divide(FullFloat left, FullFloat right, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            return DivideCore(left, right, bits, mode);
        }

        private static FullFloat DivideCore(in FullFloat a, in FullFloat b, int bits, RoundingMode mode)
        {
            bool negative = a.Negative ^ b.Negative;
            if (a.IsSpecial || b.IsSpecial)
            {
                if (a.IsNaNValue || b.IsNaNValue) return MakeNaN(bits);
                if (a.IsInfinityValue) return b.IsInfinityValue ? MakeNaN(bits) : MakeInfinity(negative, bits);
                if (b.IsInfinityValue) return MakeZero(negative, bits);
                if (b.IsZeroValue) return a.IsZeroValue ? MakeNaN(bits) : MakeInfinity(negative, bits);
                return MakeZero(negative, bits);                       // 0 / finite
            }
            if (IsCompactCase(a, b, bits)) return DivideCompact(a, b, bits, mode);
            FullInt ia = a.Magnitude(out long ea), ib = b.Magnitude(out long eb);
            return QuotientExact(negative, ia, ea - eb, ib, bits, mode);
        }

        // ---- square root ----

        public static FullFloat Sqrt(FullFloat value) => SqrtCore(value, value.Precision, RoundingMode.HalfEven);

        public static FullFloat Sqrt(FullFloat value, RoundingMode mode)
        {
            CheckMode(mode);
            return SqrtCore(value, value.Precision, mode);
        }

        public static FullFloat Sqrt(FullFloat value, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            return SqrtCore(value, bits, mode);
        }

        private static FullFloat SqrtCore(in FullFloat x, int bits, RoundingMode mode)
        {
            if (x.IsSpecial)
            {
                if (x.IsNaNValue) return MakeNaN(bits);
                if (x.IsZeroValue) return MakeZero(x.Negative, bits);          // √(-0) = -0
                return x.Negative ? MakeNaN(bits) : MakeInfinity(false, bits);
            }
            if (x.Negative) return MakeNaN(bits);
            if (bits <= 128 && x._big == null && !ForceReferencePath) return SqrtCompact(x, bits, mode);
            FullInt i = x.Magnitude(out long e);
            if ((e & 1) != 0) { i <<= 1; e -= 1; }
            // an even shift that gives the root at least bits + 2 bits; the remainder is the sticky bit
            long half = Math.Max(0, bits + 2L - i.GetBitLength() / 2);
            i <<= checked((int)(2 * half)); e -= 2 * half;
            var (root, rem) = FullInt.IntegerSqrtRem(i);
            return FromExact(false, root, e / 2, !rem.IsZero, bits, mode);
        }

        // ---- fused multiply-add: a·b + c with one rounding ----

        public static FullFloat FusedMultiplyAdd(FullFloat left, FullFloat right, FullFloat addend) =>
            FmaCore(left, right, addend, Math.Max(ResultPrecision(left, right), addend.Precision), RoundingMode.HalfEven);

        public static FullFloat FusedMultiplyAdd(FullFloat left, FullFloat right, FullFloat addend, RoundingMode mode)
        {
            CheckMode(mode);
            return FmaCore(left, right, addend, Math.Max(ResultPrecision(left, right), addend.Precision), mode);
        }

        public static FullFloat FusedMultiplyAdd(FullFloat left, FullFloat right, FullFloat addend, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            return FmaCore(left, right, addend, bits, mode);
        }

        private static FullFloat FmaCore(in FullFloat a, in FullFloat b, in FullFloat c, int bits, RoundingMode mode)
        {
            bool np = a.Negative ^ b.Negative, nc = c.Negative;
            if (a.IsNaNValue || b.IsNaNValue || c.IsNaNValue) return MakeNaN(bits);
            if (a.IsInfinityValue || b.IsInfinityValue)
            {
                if (a.IsZeroValue || b.IsZeroValue) return MakeNaN(bits);            // 0 · ∞
                return c.IsInfinityValue && nc != np ? MakeNaN(bits) : MakeInfinity(np, bits);
            }
            if (c.IsInfinityValue) return MakeInfinity(nc, bits);
            if (a.IsZeroValue || b.IsZeroValue)
                return c.IsZeroValue ? MakeZero(ZeroSumSign(np, nc, mode), bits) : c.RoundTo(nc, bits, mode);
            if (IsCompactCase(a, b, bits) && c._big == null)
                return c.IsZeroValue ? MultiplyCompact(a, b, bits, mode) : FmaCompact(np, a, b, nc, c, bits, mode);
            FullInt ia = a.Magnitude(out long ea), ib = b.Magnitude(out long eb);
            FullInt ip = ia * ib;
            if (c.IsZeroValue) return FromExact(np, ip, ea + eb, false, bits, mode);
            FullInt ic = c.Magnitude(out long ec);
            return SumExact(np, ip, ea + eb, nc, ic, ec, bits, mode);
        }

        // ---- sign ----

        /// <summary>-x: exact, the sign of zero and ∞ flips too.</summary>
        public static FullFloat Negate(FullFloat value) => value.WithSign(!value.Negative);

        /// <summary>|x|: exact.</summary>
        public static FullFloat Abs(FullFloat value) => value.WithSign(false);

        // ---- operators ----

        public static FullFloat operator +(FullFloat a, FullFloat b) => AddCore(a, b, false, ResultPrecision(a, b), RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, FullFloat b) => AddCore(a, b, true, ResultPrecision(a, b), RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, FullFloat b) => MultiplyCore(a, b, ResultPrecision(a, b), RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, FullFloat b) => DivideCore(a, b, ResultPrecision(a, b), RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat x) => x.WithSign(!x.Negative);
        public static FullFloat operator +(FullFloat x) => x;

        // An integer operand is exact and does not bring a precision: the result has the precision of
        // the FullFloat operand, rounded once (design §4: `x24 * 3` has 24 bits, `x24 * (FullFloat)3` 128).
        // long and ulong take every built-in integer type; a FullInt longer than the precision is rounded.

        public static FullFloat operator +(FullFloat a, long b) => AddCore(a, b, false, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator +(long a, FullFloat b) => AddCore(a, b, false, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, long b) => AddCore(a, b, true, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(long a, FullFloat b) => AddCore(a, b, true, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, long b) => MultiplyCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(long a, FullFloat b) => MultiplyCore(a, b, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, long b) => DivideCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(long a, FullFloat b) => DivideCore(a, b, b.Precision, RoundingMode.HalfEven);

        public static FullFloat operator +(FullFloat a, ulong b) => AddCore(a, b, false, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator +(ulong a, FullFloat b) => AddCore(a, b, false, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, ulong b) => AddCore(a, b, true, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(ulong a, FullFloat b) => AddCore(a, b, true, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, ulong b) => MultiplyCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(ulong a, FullFloat b) => MultiplyCore(a, b, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, ulong b) => DivideCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(ulong a, FullFloat b) => DivideCore(a, b, b.Precision, RoundingMode.HalfEven);

        public static FullFloat operator +(FullFloat a, FullInt b) => AddCore(a, b, false, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator +(FullInt a, FullFloat b) => AddCore(a, b, false, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullFloat a, FullInt b) => AddCore(a, b, true, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator -(FullInt a, FullFloat b) => AddCore(a, b, true, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullFloat a, FullInt b) => MultiplyCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator *(FullInt a, FullFloat b) => MultiplyCore(a, b, b.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullFloat a, FullInt b) => DivideCore(a, b, a.Precision, RoundingMode.HalfEven);
        public static FullFloat operator /(FullInt a, FullFloat b) => DivideCore(a, b, b.Precision, RoundingMode.HalfEven);
    }
}
