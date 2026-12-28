using System;
using System.Runtime.CompilerServices;

namespace FullNumerics
{
    // The compact arithmetic (design §3.2): operands of one or two words and a result of at most
    // 128 bits, on machine words alone: no FullInt, no allocation. Each operation leaves a
    // normalized mantissa of 128 bits, a guard word and a sticky flag to RoundCompact, the one
    // place where the compact path rounds and checks the exponent range.
    // The square root and the fused multiply-add still take the reference path.
    public readonly partial struct FullFloat
    {
        /// <summary>Test hook: every operation takes the reference path, so the two can be compared.</summary>
        internal static bool ForceReferencePath;

        // both operands finite and non-zero in the compact form, the result within it
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsCompactCase(in FullFloat a, in FullFloat b, int bits) =>
            bits <= 128 && a._big == null && b._big == null && !ForceReferencePath;

        // The mantissa hi:lo (the top bit of hi set), then the guard word, then "something more below"
        // (sticky), at the exponent e: rounded to bits <= 128.
        private static FullFloat RoundCompact(bool negative, ulong hi, ulong lo, ulong guard, bool sticky, long e, int bits, RoundingMode mode)
        {
            bool exactPowerOfTwo = hi == TopBit && lo == 0 && guard == 0 && !sticky;
            long exactTop = e;
            bool half, rest;                // the first bit below the precision; anything below that
            ulong unitHi, unitLo;           // one unit of the last kept bit
            if (bits == 128)
            {
                half = (guard >> 63) != 0; rest = (guard << 1) != 0 || sticky;
                unitHi = 0; unitLo = 1;
            }
            else if (bits > 64)
            {
                int drop = 128 - bits;                              // 1..63 bits of lo go
                ulong low = lo & ((1UL << drop) - 1), halfBit = 1UL << (drop - 1);
                half = (low & halfBit) != 0; rest = (low & (halfBit - 1)) != 0 || guard != 0 || sticky;
                lo ^= low;
                unitHi = 0; unitLo = 1UL << drop;
            }
            else if (bits == 64)
            {
                half = (lo >> 63) != 0; rest = (lo << 1) != 0 || guard != 0 || sticky;
                lo = 0;
                unitHi = 1; unitLo = 0;
            }
            else
            {
                int drop = 64 - bits;                               // 1..63 bits of hi go
                ulong low = hi & ((1UL << drop) - 1), halfBit = 1UL << (drop - 1);
                half = (low & halfBit) != 0; rest = (low & (halfBit - 1)) != 0 || lo != 0 || guard != 0 || sticky;
                hi ^= low; lo = 0;
                unitHi = 1UL << drop; unitLo = 0;
            }
            bool up;                        // the magnitude goes up by one unit
            switch (mode)
            {
                case RoundingMode.HalfEven: up = half && (rest || ((hi & unitHi) | (lo & unitLo)) != 0); break;
                case RoundingMode.HalfUp: up = half; break;
                case RoundingMode.HalfDown: up = half && rest; break;
                case RoundingMode.Down: up = false; break;
                case RoundingMode.Up: up = half || rest; break;
                case RoundingMode.Floor: up = negative && (half || rest); break;
                default: up = !negative && (half || rest); break;   // Ceiling
            }
            if (up)
            {
                ulong l = lo + unitLo;
                ulong h = hi + unitHi + (l < lo ? 1UL : 0UL);
                if (h < hi) { h = TopBit; l = 0; e++; }             // all ones went up to the next power of two
                hi = h; lo = l;
            }
            if (e > MaxExponent) return Overflow(negative, bits, mode);
            if (e < MinExponent)
                return Underflow(negative, bits, mode, exactTop < MinExponent - 1L ? -1 : exactPowerOfTwo ? 0 : 1);
            return new FullFloat(null, hi, lo, (int)e, Pack(bits, negative));
        }

        // ---- multiplication ----

        private static FullFloat MultiplyCompact(in FullFloat a, in FullFloat b, int bits, RoundingMode mode)
        {
            ulong p3, p2, p1, p0;
            if (a._lo == 0 && b._lo == 0)
            {
                p3 = FullHelper.BigMul(a._hi, b._hi, out p2);
                p1 = 0; p0 = 0;
            }
            else
            {
                p1 = FullHelper.BigMul(a._lo, b._lo, out p0);
                ulong xh = FullHelper.BigMul(a._hi, b._lo, out ulong xl);
                ulong yh = FullHelper.BigMul(a._lo, b._hi, out ulong yl);
                p3 = FullHelper.BigMul(a._hi, b._hi, out p2);
                ulong t = p1 + xl;
                ulong c = t < p1 ? 1UL : 0UL;
                p1 = t + yl;
                c += p1 < t ? 1UL : 0UL;                            // the carry into word 2: 0..2
                t = p2 + xh;
                ulong c2 = t < p2 ? 1UL : 0UL;
                ulong u = t + yh;
                c2 += u < t ? 1UL : 0UL;
                p2 = u + c;
                c2 += p2 < u ? 1UL : 0UL;
                p3 += c2;
            }
            long e = (long)a._exp + b._exp;
            if ((long)p3 < 0) e++;                                  // the product of two fractions of [1, 2) is in [1, 4)
            else
            {
                p3 = (p3 << 1) | (p2 >> 63); p2 = (p2 << 1) | (p1 >> 63); p1 = (p1 << 1) | (p0 >> 63); p0 <<= 1;
            }
            return RoundCompact(a.Negative ^ b.Negative, p3, p2, p1, p0 != 0, e, bits, mode);
        }

        // ---- addition and subtraction: ±a ± b with the signs given ----

        private static FullFloat AddCompact(bool na, in FullFloat a, bool nb, in FullFloat b, int bits, RoundingMode mode)
        {
            ulong ah = a._hi, al = a._lo, bh = b._hi, bl = b._lo;
            long e = a._exp, d = e - b._exp;
            if (d < 0 || (d == 0 && (ah < bh || (ah == bh && al < bl))))
            {
                // the larger magnitude first
                (ah, bh) = (bh, ah); (al, bl) = (bl, al); (na, nb) = (nb, na);
                e = b._exp; d = -d;
            }
            // b shifted right by d into three words; sticky: bits of b went below them
            ulong b2, b1, b0;
            bool sticky = false;
            if (d < 64)
            {
                if (d == 0) { b2 = bh; b1 = bl; b0 = 0; }
                else
                {
                    int s = (int)d;
                    b2 = bh >> s; b1 = (bh << (64 - s)) | (bl >> s); b0 = bl << (64 - s);
                }
            }
            else if (d < 128)
            {
                b2 = 0;
                if (d == 64) { b1 = bh; b0 = bl; }
                else
                {
                    int s = (int)d - 64;
                    b1 = bh >> s; b0 = (bh << (64 - s)) | (bl >> s); sticky = (bl << (64 - s)) != 0;
                }
            }
            else if (d < 192)
            {
                b2 = 0; b1 = 0;
                if (d == 128) { b0 = bh; sticky = bl != 0; }
                else
                {
                    int s = (int)d - 128;
                    b0 = bh >> s; sticky = (bh << (64 - s)) != 0 || bl != 0;
                }
            }
            else
            {
                b2 = 0; b1 = 0; b0 = 0; sticky = true;
            }

            ulong r2, r1, r0;
            if (na == nb)
            {
                r0 = b0;
                r1 = al + b1;
                ulong c = r1 < al ? 1UL : 0UL;
                r2 = ah + b2;
                bool carry = r2 < ah;
                r2 += c;
                carry |= r2 < c;
                if (carry)
                {
                    sticky |= (r0 & 1) != 0;
                    r0 = (r0 >> 1) | (r1 << 63); r1 = (r1 >> 1) | (r2 << 63); r2 = (r2 >> 1) | TopBit;
                    e++;
                }
            }
            else
            {
                // a - b. When bits of b went below the three words the difference is just below a - b':
                // one unit of the last word less, with "something more below" (the unknown bits stay
                // far below the rounding position: a shift of at most one bit follows in that case)
                ulong s = sticky ? 1UL : 0UL;
                r0 = 0UL - b0 - s;
                ulong borrow = (b0 | s) != 0 ? 1UL : 0UL;
                r1 = al - b1 - borrow;
                borrow = al < b1 || (al == b1 && borrow != 0) ? 1UL : 0UL;
                r2 = ah - b2 - borrow;
                if (r2 == 0)
                {
                    if (r1 == 0)
                    {
                        if (r0 == 0) return MakeZero(ZeroSumSign(na, nb, mode), bits);     // sticky is false here
                        r2 = r0; r1 = 0; r0 = 0; e -= 128;
                    }
                    else
                    {
                        r2 = r1; r1 = r0; r0 = 0; e -= 64;
                    }
                }
                int lz = FullHelper.LeadingZeroCount(r2);
                if (lz != 0)
                {
                    r2 = (r2 << lz) | (r1 >> (64 - lz)); r1 = (r1 << lz) | (r0 >> (64 - lz)); r0 <<= lz;
                    e -= lz;
                }
            }
            return RoundCompact(na, r2, r1, r0, sticky, e, bits, mode);
        }

        // ---- division ----

        private static FullFloat DivideCompact(in FullFloat a, in FullFloat b, int bits, RoundingMode mode)
        {
            ulong d1 = b._hi, d0 = b._lo;
            ulong n1 = a._hi, n0 = a._lo;
            long e = (long)a._exp - b._exp;
            // a / b is in (1/2, 2): the leading quotient bit is 1 exactly when a >= b
            bool lead = n1 > d1 || (n1 == d1 && n0 >= d0);
            if (lead)
            {
                ulong t = n0 - d0;
                n1 = n1 - d1 - (n0 < d0 ? 1UL : 0UL);
                n0 = t;
            }
            else e--;
            // two quotient words from the remainder (n1:n0) < (d1:d0)
            ulong v = FullHelper.Reciprocal3By2(d1, d0);
            ulong q1 = FullHelper.Div3By2(n1, n0, 0, d1, d0, v, out ulong r1, out ulong r0);
            ulong q0 = FullHelper.Div3By2(r1, r0, 0, d1, d0, v, out r1, out r0);
            bool remainder = (r1 | r0) != 0;
            if (lead)
            {
                // 1:q1:q0 is 129 bits: the last one is the guard bit
                return RoundCompact(a.Negative ^ b.Negative, TopBit | (q1 >> 1), (q1 << 63) | (q0 >> 1), q0 << 63, remainder, e, bits, mode);
            }
            // q1:q0 is the mantissa (its top bit is set: the quotient is above 1/2); the guard bit is
            // the next quotient bit: 2·remainder against the divisor
            ulong guard = 0;
            if (remainder)
            {
                bool over = (r1 >> 63) != 0;                        // 2·remainder does not fit two words
                ulong t1 = (r1 << 1) | (r0 >> 63), t0 = r0 << 1;
                if (over || t1 > d1 || (t1 == d1 && t0 >= d0))
                {
                    guard = TopBit;
                    remainder = over || t1 != d1 || t0 != d0;       // exactly half: nothing more below
                }
            }
            return RoundCompact(a.Negative ^ b.Negative, q1, q0, guard, remainder, e, bits, mode);
        }
    }
}
