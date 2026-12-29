using System;
using System.Runtime.CompilerServices;

namespace FullNumerics
{
    // The compact arithmetic (design §3.2): operands of one or two words and a result of at most
    // 128 bits, on machine words alone: no FullInt, no allocation. Each operation leaves a
    // normalized mantissa of 128 bits, a guard word and a sticky flag to RoundCompact, the one
    // place where the compact path rounds and checks the exponent range.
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

        // the exact product of two compact mantissas as four words with the top bit set; returns its exponent
        private static long Product(in FullFloat a, in FullFloat b, out ulong p3, out ulong p2, out ulong p1, out ulong p0)
        {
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
            if ((long)p3 < 0) return e + 1;                         // the product of two fractions of [1, 2) is in [1, 4)
            p3 = (p3 << 1) | (p2 >> 63); p2 = (p2 << 1) | (p1 >> 63); p1 = (p1 << 1) | (p0 >> 63); p0 <<= 1;
            return e;
        }

        private static FullFloat MultiplyCompact(in FullFloat a, in FullFloat b, int bits, RoundingMode mode)
        {
            long e = Product(a, b, out ulong p3, out ulong p2, out ulong p1, out ulong p0);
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
        // ---- square root ----

        // floor(√(a1:a0)) for a1 >= 2^62 (the root is at least 2^63), and the remainder a - s²:
        // at most 2s, so rh is 0 or 1
        private static ulong SqrtRem128(ulong a1, ulong a0, out ulong rh, out ulong rl)
        {
            ulong s;
            if (a1 == ulong.MaxValue) s = ulong.MaxValue;
            else
            {
                // a seed from double (some 2^12 off), one Newton step, then the exact fix-up below
                double x = Math.Sqrt(a1 * 18446744073709551616.0 + a0);
                s = x >= 18446744073709551615.0 ? ulong.MaxValue : (ulong)x;
                if (s <= a1) s = a1 + 1;                            // the quotient below must fit one word
                ulong q = FullHelper.Div128(a1, a0, s, out _);
                s = (s >> 1) + (q >> 1) + (s & q & 1);
            }
            while (true)
            {
                ulong ph = FullHelper.BigMul(s, s, out ulong pl);
                if (ph > a1 || (ph == a1 && pl > a0)) { s--; continue; }
                rl = a0 - pl;
                rh = a1 - ph - (a0 < pl ? 1UL : 0UL);
                ulong th = s >> 63, tl = s << 1;
                if (rh > th || (rh == th && rl > tl)) { s++; continue; }
                return s;
            }
        }

        // x > 0, compact. The root of the four-word integer N = M·2^127 (even exponent) or M·2^128 (odd:
        // 2M in [2, 4)) has 128 bits with the top one set; the next bit and "anything below" come from
        // the remainder. The root of four words from the root of the top two and one division.
        private static FullFloat SqrtCompact(in FullFloat x, int bits, RoundingMode mode)
        {
            ulong n3, n2, n1;
            long e = x._exp;
            if ((e & 1) == 0) { n3 = x._hi >> 1; n2 = (x._hi << 63) | (x._lo >> 1); n1 = x._lo << 63; }
            else { n3 = x._hi; n2 = x._lo; n1 = 0; e--; }

            ulong s1 = SqrtRem128(n3, n2, out ulong rh, out ulong rl);
            // (r·2^64 + n1) / (2·s1) through a division by s1. r <= 2·s1: first r / s1 (0, 1 or 2)
            ulong t = 0;
            while (rh != 0 || rl >= s1)
            {
                rh -= rl < s1 ? 1UL : 0UL;
                rl -= s1;
                t++;
            }
            ulong ql = FullHelper.Div128(rl, n1, s1, out ulong ul);     // the quotient by s1 is t·2^64 + ql
            ulong uh = 0;
            if ((ql & 1) != 0)                                          // halving it: the odd bit goes back to the remainder
            {
                ul += s1;
                if (ul < s1) uh = 1;
            }
            ulong q = (t << 63) | (ql >> 1);
            if (t == 2)
            {
                // the quotient is 2^64 exactly: one less, 2·s1 more in the remainder
                q = ulong.MaxValue;
                ulong add = s1 << 1;
                ul += add;
                uh += (s1 >> 63) + (ul < add ? 1UL : 0UL);
            }
            // remainder = u·2^64 - q² (the lowest word of N is zero), in three words
            ulong qh = FullHelper.BigMul(q, q, out ulong qlo);
            ulong r0 = 0UL - qlo;
            ulong borrow = qlo != 0 ? 1UL : 0UL;
            ulong r1 = ul - qh - borrow;
            borrow = ul < qh || (ul == qh && borrow != 0) ? 1UL : 0UL;
            ulong r2 = uh - borrow;
            ulong sh = s1, sl = q;
            if (uh < borrow)
            {
                // negative: the root is one less and the remainder 2·root + 1 more (once is enough)
                if (sl == 0) sh--;
                sl--;
                ulong a0 = (sl << 1) | 1, a1 = (sh << 1) | (sl >> 63), a2 = sh >> 63;
                r0 += a0;
                ulong c = r0 < a0 ? 1UL : 0UL;
                r1 += a1;
                ulong c1 = r1 < a1 ? 1UL : 0UL;
                r1 += c;
                c1 += r1 < c ? 1UL : 0UL;
                r2 += a2 + c1;
            }
            // √N >= root + 1/2 exactly when the remainder is above the root (and then never a tie: N is an integer)
            bool above = r2 != 0 || r1 > sh || (r1 == sh && r0 > sl);
            return RoundCompact(false, sh, sl, above ? TopBit : 0, (r2 | r1 | r0) != 0, e >> 1, bits, mode);
        }

        // ---- fused multiply-add: ±(a·b) ± c with the signs given, all three compact ----

        // The exact product has four words and c two, at any distance. Both go into a window of six
        // words under the top of the larger one: what does not fit is far below the rounding position
        // and becomes the sticky flag (as in AddCompact, with a borrow of one unit when subtracting).
        private static FullFloat FmaCompact(bool np, in FullFloat a, in FullFloat b, bool nc, in FullFloat c, int bits, RoundingMode mode)
        {
            const int W = 6;
            long ep = Product(a, b, out ulong p3, out ulong p2, out ulong p1, out ulong p0);
            long ec = c._exp;
            Span<ulong> x = stackalloc ulong[W];        // the larger magnitude, at the top
            Span<ulong> y = stackalloc ulong[W];        // the smaller, shifted right
            Span<ulong> small = stackalloc ulong[4];
            x.Clear(); y.Clear();
            bool productFirst = ep > ec || (ep == ec && (p3 > c._hi || (p3 == c._hi && (p2 > c._lo || (p2 == c._lo && (p1 | p0) != 0)))));
            bool negative;
            long e, d;
            if (productFirst || (ep == ec && p3 == c._hi && p2 == c._lo))       // the product is larger, or they are equal
            {
                x[0] = p3; x[1] = p2; x[2] = p1; x[3] = p0;
                small[0] = c._hi; small[1] = c._lo; small[2] = 0; small[3] = 0;
                negative = np; e = ep; d = ep - ec;
            }
            else
            {
                x[0] = c._hi; x[1] = c._lo;
                small[0] = p3; small[1] = p2; small[2] = p1; small[3] = p0;
                negative = nc; e = ec; d = ec - ep;
            }
            bool sticky = false;
            if (d >= 64 * W) sticky = true;             // the smaller term is not zero
            else
            {
                int words = (int)(d >> 6), s = (int)(d & 63);
                for (int i = 0; i < 4; i++)
                {
                    ulong w = small[i];
                    int j = i + words;
                    if (j < W) y[j] |= w >> s; else sticky |= w != 0;
                    if (s != 0)
                    {
                        ulong low = w << (64 - s);
                        if (j + 1 < W) y[j + 1] |= low; else sticky |= low != 0;
                    }
                }
            }
            if (np == nc)
            {
                ulong carry = 0;
                for (int i = W - 1; i >= 0; i--)
                {
                    ulong t = x[i] + y[i];
                    ulong c1 = t < x[i] ? 1UL : 0UL;
                    t += carry;
                    c1 += t < carry ? 1UL : 0UL;
                    x[i] = t; carry = c1;
                }
                if (carry != 0)
                {
                    sticky |= (x[W - 1] & 1) != 0;
                    for (int i = W - 1; i > 0; i--) x[i] = (x[i] >> 1) | (x[i - 1] << 63);
                    x[0] = (x[0] >> 1) | TopBit;
                    e++;
                }
            }
            else
            {
                ulong borrow = sticky ? 1UL : 0UL;
                for (int i = W - 1; i >= 0; i--)
                {
                    ulong t = x[i] - y[i];
                    ulong b1 = x[i] < y[i] ? 1UL : 0UL;
                    ulong u = t - borrow;
                    b1 += t < borrow ? 1UL : 0UL;
                    x[i] = u; borrow = b1;
                }
                int first = 0;
                while (first < W && x[first] == 0) first++;
                if (first == W) return MakeZero(ZeroSumSign(np, nc, mode), bits);       // exact cancellation (sticky is false)
                if (first != 0)
                {
                    for (int i = 0; i < W; i++) x[i] = i + first < W ? x[i + first] : 0;
                    e -= 64L * first;
                }
                int lz = FullHelper.LeadingZeroCount(x[0]);
                if (lz != 0)
                {
                    for (int i = 0; i < W - 1; i++) x[i] = (x[i] << lz) | (x[i + 1] >> (64 - lz));
                    x[W - 1] <<= lz;
                    e -= lz;
                }
            }
            return RoundCompact(negative, x[0], x[1], x[2], sticky || (x[3] | x[4] | x[5]) != 0, e, bits, mode);
        }
    }
}
