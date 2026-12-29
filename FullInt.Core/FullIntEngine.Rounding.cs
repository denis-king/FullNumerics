using System;
using System.Threading;

namespace FullNumerics
{
    // Rounded division and the powers of 10 (FullInt.Rounding.cs has the API). A rounded quotient is
    // the truncated one, moved one step away from zero when the mode asks for it; the halves are
    // decided by comparing 2·|remainder| with |divisor|, word by word, without a doubled copy.
    internal sealed partial class FullIntEngine
    {
        private const int Pow10Cached = 1024;
        private static readonly FullInt?[] _pow10 = new FullInt?[Pow10Cached];
        private static readonly FullInt One = new FullInt(1), MinusOne = new FullInt(-1), Zero0 = new FullInt(0);

        [ThreadStatic] private static FullInt? _remainderScratch;   // a remainder or a shifted operand, briefly

        internal static void CheckMode(RoundingMode mode)
        {
            if ((uint)mode > (uint)RoundingMode.Ceiling) throw new ArgumentOutOfRangeException(nameof(mode));
        }

        private static void CheckExponent(int exponent)
        {
            if (exponent < 0) throw new ArgumentOutOfRangeException(nameof(exponent), "exponent must be non-negative.");
        }

        // 10^k for k > 19 (never handed out: FullInt is mutable)
        private static FullInt Pow10(int k)
        {
            if (k < Pow10Cached)
            {
                var p = Volatile.Read(ref _pow10[k]);
                if (p == null)
                {
                    p = FullInt.Pow5(k) << k;
                    Volatile.Write(ref _pow10[k], p);   // a race makes the same value twice
                }
                return p;
            }
            var last = Volatile.Read(ref _lastPow10);
            if (last != null && last.Exponent == k) return last.Value;
            var v = FullInt.Pow5(k) << k;
            Volatile.Write(ref _lastPow10, new FullInt.CachedPower(k, v));   // FullDecimal repeats its scales
            return v;
        }
        private static FullInt.CachedPower? _lastPow10;

        // whether the truncated quotient moves one step away from zero; half: 2·|r| against |d|
        private static bool RoundAway(RoundingMode mode, bool negative, int half, bool odd)
        {
            switch (mode)
            {
                case RoundingMode.Down: return false;
                case RoundingMode.Up: return true;
                case RoundingMode.Floor: return negative;
                case RoundingMode.Ceiling: return !negative;
                case RoundingMode.HalfUp: return half >= 0;
                case RoundingMode.HalfDown: return half > 0;
                default: return half > 0 || (half == 0 && odd);   // HalfEven
            }
        }

        private void StepAway(FullInt q, bool negative) => addInto(q, q, negative ? MinusOne : One, negate2: false);

        // 2·r against d, magnitudes most significant first (leading zeros allowed)
        private static int CompareTwice(ulong[] r, ulong[] d)
        {
            int rt = 0, dt = 0;
            while (rt < r.Length && r[rt] == 0) rt++;
            while (dt < d.Length && d[dt] == 0) dt++;
            int rn = r.Length - rt, dn = d.Length - dt;
            for (int j = Math.Max(rn + 1, dn) - 1; j >= 0; j--)
            {
                // word j (little-endian) of 2·r
                ulong a = j < rn ? r[r.Length - 1 - j] << 1 : 0;
                if (j > 0 && j - 1 < rn) a |= r[r.Length - j] >> 63;
                ulong b = j < dn ? d[d.Length - 1 - j] : 0;
                if (a != b) return a > b ? 1 : -1;
            }
            return 0;
        }

        internal void divideRoundedInto(FullInt result, FullInt dividend, FullInt divisor, RoundingMode mode)
        {
            CheckMode(mode);
            if (divisor.IsZero) throw new DivideByZeroException();
            bool negative = dividend.IsNegative != divisor.IsNegative;
            // |divisor| is needed after the division, which may write over it
            ulong[] d = ReferenceEquals(result, divisor) ? (ulong[])divisor.value.Clone() : divisor.value;
            var r = _remainderScratch ??= new FullInt(0);
            divRemInto(result, r, dividend, divisor);
            if (!r.IsZero)
            {
                int half = CompareTwice(r.value, d);
                if (RoundAway(mode, negative, half, !result.IsEven)) StepAway(result, negative);
            }
            if (r.value.Length > 64) _remainderScratch = null;   // keep no long buffer per thread
        }

        internal void multiplyByPow10Into(FullInt result, FullInt value, int exponent)
        {
            CheckExponent(exponent);
            if (exponent <= 19) { multWordInto(result, value, FullInt.SmallPow10[exponent]); return; }
            if (value.IsZero) { WriteWord(result, 0, false); return; }   // no power built
            // (value·5^k)·2^k: the multiplier a third shorter than 10^k, the shift last (linear) -
            // shifted first, value took k/64 zero low words into the product (2 words · 10^2000:
            // 1.34 µs -> 0.13); the product into the scratch, the shift into result (it may be value)
            var s = _remainderScratch ??= new FullInt(0);
            multInto(s, value, FullInt.Pow5(exponent));
            shiftLeftInto(result, s, exponent);
            if (s.value.Length > 64) _remainderScratch = null;
        }

        internal void divideByPow10Into(FullInt result, FullInt value, int exponent, RoundingMode mode)
        {
            CheckMode(mode);
            CheckExponent(exponent);
            bool negative = value.IsNegative;
            if (exponent > 19 && FullInt.BelowHalfPow10(value, exponent))
            {
                // the quotient is 0 and |value| is below half of 10^k: no power, no division
                bool nonzero = !value.IsZero;
                WriteWord(result, 0, false);
                if (nonzero && RoundAway(mode, negative, -1, false)) StepAway(result, negative);
                return;
            }
            if (exponent > 19)
            {
                if (tryDivideByPow10Short(result, value, exponent, mode)) return;
                if (value.value.Length >= ViaPow5FromWords && value.value.Length < ViaPow5BelowWords) divideByPow10ViaPow5(result, value, exponent, mode);
                else divideRoundedInto(result, value, Pow10(exponent), mode);
                return;
            }
            ulong p = FullInt.SmallPow10[exponent];
            ulong rem = divRemWordInto(result, value, p);
            if (rem == 0) return;
            ulong rest = p - rem;   // 2·rem may not fit a word
            int half = rem > rest ? 1 : rem == rest ? 0 : -1;
            if (RoundAway(mode, negative, half, !result.IsEven)) StepAway(result, negative);
        }

        // target = |value| >> shift from the top words (whatever value's sign; target must not be
        // value); false when nothing is left (target not written)
        private static bool magnitudeShiftRightInto(FullInt target, FullInt value, long shift)
        {
            Span<ulong> v = FullHelper.DeleteZeros(value.value);
            long ws = shift >> 6;
            int bs = (int)(shift & 63);
            if (ws >= v.Length) return false;
            int len = v.Length - (int)ws;
            ulong[] b = target.WritableBuffer(len, mustBeNew: false);
            int off = b.Length - len;
            if (off > 0) b.AsSpan(0, off).Clear();
            for (int i = 0; i < len; i++)
                b[off + i] = bs == 0 ? v[i] : (v[i] >> bs) | (i > 0 ? v[i - 1] << (64 - bs) : 0);
            target.SetResult(false);
            return true;
        }

        // bit j of a magnitude (most significant first, leading zeros allowed), and whether any bit
        // in [0, j) is set
        private static bool MagnitudeBit(ulong[] w, long j)
        {
            long wi = w.Length - 1 - (j >> 6);
            return wi >= 0 && ((w[wi] >> (int)(j & 63)) & 1) != 0;
        }

        private static bool MagnitudeAnyBelow(ulong[] w, long j)
        {
            long full = j >> 6;
            for (long i = 0; i < full && i < w.Length; i++) if (w[w.Length - 1 - i] != 0) return true;
            int part = (int)(j & 63);
            return full < w.Length && part != 0 && (w[w.Length - 1 - full] & ((1UL << part) - 1)) != 0;
        }

        // ---- the exact quotient by 10^k = 5^k·2^k: (|m| >> k) / 5^k ----
        //
        // |m| = a·2^k + low and a = q·5^k + r5 give |m| = q·10^k + rem with rem = r5·2^k + low: the
        // divisor about 30 % shorter than 10^k and the dividend k bits shorter. The half: 2·rem
        // against 5^k·2^k, with d = 5^k - 2·r5 (odd, 5^k is): d >= 3 below; d <= -1 above; d = 1 as
        // low against 2^(k-1), bit k - 1 of m and the bits under it.
        // below 64 words the extra shift and checks cost about what the shorter divisor saves; from
        // 64 to 4096 words 1.05-1.5x (C++ 1.12-1.43x from 128) with 25-75 % of the digits cut. At
        // 10 000 words some shapes of the division lose (C# cut 30-40 % 0.86x, C++ 75 % 0.66x), so
        // not past 8192 words
        private const int ViaPow5FromWords = 64, ViaPow5BelowWords = 8192;

        private void divideByPow10ViaPow5(FullInt result, FullInt value, int k, RoundingMode mode)
        {
            bool negative = value.IsNegative;
            ulong[] w = value.value;
            bool lowHalf = MagnitudeBit(w, k - 1), lowUnder = MagnitudeAnyBelow(w, k - 1);
            var a = _remainderScratch ??= new FullInt(0);
            if (!magnitudeShiftRightInto(a, value, k)) WriteWord(a, 0, false);
            var r5 = _pow5Remainder ??= new FullInt(0);
            FullInt p5 = FullInt.Pow5(k);
            divRemInto(result, r5, a, p5);   // result = q >= 0 (value read above: result may be value)
            if (!r5.IsZero || lowHalf || lowUnder)
            {
                int half;
                if (CompareTwice(r5.value, p5.value) > 0) half = 1;   // 2·r5 > 5^k: d <= -1
                else
                {
                    addInto(r5, r5, One, negate2: false);
                    half = CompareTwice(r5.value, p5.value) < 0 ? -1   // 2·r5 + 2 < 5^k: d >= 3
                         : lowHalf ? (lowUnder ? 1 : 0) : -1;           // d = 1
                }
                if (RoundAway(mode, negative, half, !result.IsEven)) addInto(result, result, One, negate2: false);
            }
            if (negative) addInto(result, Zero0, result, negate2: true);
            if (a.value.Length > 64) _remainderScratch = null;   // keep no long buffers per thread
            if (r5.value.Length > 64) _pow5Remainder = null;
        }
        [ThreadStatic] private static FullInt? _pow5Remainder;

        // ---- a short quotient by 10^k: from the top words of the value, never 10^k whole ----
        //
        // 5^k in [lo, hi]·2^s, lo and hi of about W bits, so 10^k in [lo, hi]·2^t with t = s + k. With
        // M = |m| >> t, |m| in [M·2^t, (M + 1)·2^t) and x = |m| / 10^k in [M / hi, (M + 1) / lo). With
        // H = floor(2M / hi) and a nonzero remainder 2x > H; if also 2(M + 1) < (H + 1)·lo, 2x < H + 1:
        // 2x strictly inside (H, H + 1), so the quotient is H >> 1, the remainder is not 0 and H's
        // parity says above or below a half. Otherwise (exact multiples and halves of 10^k, and a few
        // near them) undecided: the exact division. W = the quotient's bits + 128.
        private sealed class ShortQuotientScratch
        {
            public int K = -1;
            public long W, S;   // the bounds' width and scale
            public FullInt Lo = new FullInt(0), Hi = new FullInt(0);
            public FullInt M = new FullInt(0), T = new FullInt(0), H = new FullInt(0), R = new FullInt(0), A = new FullInt(0), C = new FullInt(0);
        }
        [ThreadStatic] private static ShortQuotientScratch? _shortQuotient;

        private const double Log2Of10 = 3.3219280948873623;
        // below this the exact division by the cached 10^k is the faster (about 200 ns here against
        // 90-235 ns there up to 64 words, 470-860 at 256)
        private const long ShortQuotientFromBits = 100 * 64;

        // lo·2^s <= 5^k <= hi·2^s, lo of at least w bits (exact while 5^k fits); the last k kept. With
        // the length limit k is above 1445 here (n >= 6400 bits, k·log2 10 >= 3n/4), past the cached powers
        private void pow5Bounds(ShortQuotientScratch c, int k, long w)
        {
            if (c.K == k && c.W >= w) return;
            c.K = -1;   // the key last: an exception below must not leave half-made bounds under it
            // two powerings, one cut down and one cut up at every step
            WriteWord(c.Lo, 1, false);
            WriteWord(c.Hi, 1, false);
            long s = 0;
            FullInt t1 = c.T, t2 = c.H;   // free until the division
            for (int b = 63 - FullHelper.LeadingZeroCount((ulong)k); b >= 0; b--)
            {
                multInto(t1, c.Lo, c.Lo);
                multInto(t2, c.Hi, c.Hi);
                s *= 2;
                if (((k >> b) & 1) != 0) { multWordInto(c.Lo, t1, 5); multWordInto(c.Hi, t2, 5); }
                else { WriteWords(c.Lo, t1.value, false); WriteWords(c.Hi, t2.value, false); }
                long bl = c.Lo.MagnitudeBitLength();
                if (bl > w)
                {
                    int r = (int)(bl - w);
                    shiftRightInto(c.Lo, c.Lo, r);
                    shiftRightInto(c.Hi, c.Hi, r);
                    addInto(c.Hi, c.Hi, One, negate2: false);   // the dropped bits rounded up
                    s += r;
                }
            }
            c.S = s;
            c.W = w;
            c.K = k;
        }

        private bool tryDivideByPow10Short(FullInt result, FullInt value, int k, RoundingMode mode)
        {
            long n = value.MagnitudeBitLength();
            if (n < ShortQuotientFromBits) return false;
            double qb = n - k * Log2Of10;
            if (qb < -2 || qb > n / 4.0) return false;
            var c = _shortQuotient ??= new ShortQuotientScratch();
            long w = (long)Math.Max(qb, 0) + 128;
            pow5Bounds(c, k, w);
            long t = c.S + k;

            // M = |m| >> t from m's top words (m read here only, so result may be m)
            if (!magnitudeShiftRightInto(c.M, value, t)) return false;

            shiftLeftInto(c.T, c.M, 1);
            divRemInto(c.H, c.R, c.T, c.Hi);   // H = floor(2M / hi)
            if (c.R.IsZero) return false;
            addInto(c.T, c.H, One, negate2: false);
            multInto(c.A, c.T, c.Lo);           // (H + 1)·lo
            addInto(c.T, c.M, One, negate2: false);
            shiftLeftInto(c.C, c.T, 1);         // 2(M + 1)
            if (Compare(c.C, c.A) >= 0) return false;

            bool negative = value.IsNegative, aboveHalf = !c.H.IsEven;
            shiftRightInto(result, c.H, 1);
            if (RoundAway(mode, negative, aboveHalf ? 1 : -1, !result.IsEven)) addInto(result, result, One, negate2: false);
            if (negative) addInto(result, Zero0, result, negate2: true);
            if (c.M.value.Length > 1024) _shortQuotient = null;   // keep no long buffers per thread
            return true;
        }

        // value / 2^exponent rounded by mode: |value| >> exponent with value's sign; the round decided
        // by bit exponent - 1 (the half) and any bit below it (more than half), without a division
        internal void divideByPow2Into(FullInt result, FullInt value, int exponent, RoundingMode mode)
        {
            CheckMode(mode);
            CheckExponent(exponent);
            bool negative = value.IsNegative;
            ulong[] w = value.value;   // the magnitude, most significant first (leading zeros allowed)
            bool Bit(long j)
            {
                long wi = w.Length - 1 - (j >> 6);
                return wi >= 0 && ((w[wi] >> (int)(j & 63)) & 1) != 0;
            }
            bool Below(long j)   // any bit in [0, j)
            {
                long full = j >> 6;
                for (long i = 0; i < full && i < w.Length; i++) if (w[w.Length - 1 - i] != 0) return true;
                int part = (int)(j & 63);
                return full < w.Length && part != 0 && (w[w.Length - 1 - full] & ((1UL << part) - 1)) != 0;
            }
            bool inexact = exponent > 0 && Below(exponent);
            int half = !inexact ? 0 : Bit(exponent - 1) ? (Below(exponent - 1) ? 1 : 0) : -1;
            bool odd = Bit(exponent);
            shiftRightWords(result, FullHelper.DeleteZeros(w), w, exponent);   // the magnitude, then value's sign
            result.SetResult(negative);
            if (inexact && RoundAway(mode, negative, half, odd)) StepAway(result, negative);
        }

        internal void divRemByPow10Into(FullInt quotient, FullInt remainder, FullInt value, int exponent)
        {
            if (ReferenceEquals(quotient, remainder)) throw new ArgumentException("quotient and remainder must be different numbers.");
            CheckExponent(exponent);
            if (exponent > 19 && FullInt.BelowHalfPow10(value, exponent))
            {
                // the quotient is 0, the remainder the value itself (read before quotient is written)
                if (!ReferenceEquals(remainder, value)) WriteWords(remainder, value.value, value.IsNegative);
                WriteWord(quotient, 0, false);
                return;
            }
            if (exponent > 19) { divRemInto(quotient, remainder, value, Pow10(exponent)); return; }
            bool negative = value.IsNegative;
            ulong rem = divRemWordInto(quotient, value, FullInt.SmallPow10[exponent]);   // quotient may be value
            WriteWord(remainder, rem, negative);
        }
    }
}
