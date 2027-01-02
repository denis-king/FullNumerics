using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace FullNumerics
{
    /// <summary>
    /// A binary floating-point number of any precision: value = ±1.xxx… × 2^E, with the precision
    /// in bits carried by the value. The special values are those of <see cref="double"/>
    /// (±0, ±∞, NaN); arithmetic throws nothing. Every result is rounded once, correctly, to its
    /// precision: the larger of the operands' unless given (docs/FULLFLOAT_DESIGN.md §3-§5).
    /// </summary>
    /// <remarks>
    /// Stage 1 of the plan: the layout is final, the arithmetic above the compact form is the slow
    /// reference (the exact result on FullInt's public operations, then one rounding).
    /// </remarks>
    [DebuggerDisplay("{DebugText,nq}")]
    public readonly partial struct FullFloat : IEquatable<FullFloat>, IComparable<FullFloat>, IComparable
    {
        // ---- the layout (design §3.2): 32 bytes ----

        // null: the compact form (a mantissa of 1 or 2 words in _hi, _lo) or a special value.
        // Otherwise the mantissa, 3 words or more, most significant first; never changed once built.
        private readonly ulong[]? _big;
        // the compact mantissa: the top bit of _hi set, _lo == 0 for one word.
        // _hi == 0 (with _big == null) marks a special value and _lo says which (the Tag constants).
        private readonly ulong _hi, _lo;
        // E: the value is in [2^E, 2^(E+1))
        private readonly int _exp;
        // (precision - D) << 2 | reserved << 1 | sign: the all-zero struct is +0 at the default precision
        private readonly uint _ps;

        private const int D = 128;
        private const ulong TagZero = 0, TagInfinity = 1, TagNaN = 16;   // 2..15 reserved (symbolic constants, §4)
        private const ulong TopBit = 1UL << 63;

        /// <summary>The working limits of E (design §3.4; final ones: F7).</summary>
        internal const int MinExponent = -(1 << 30), MaxExponent = (1 << 30) - 2;

        /// <summary>The precision of everything nobody gave a precision to: 128 bits.</summary>
        public static int DefaultPrecision => D;

        /// <summary>The largest precision, in bits (the resource rule; provisional).</summary>
        public static int MaxPrecision => MaxBits;
        private const int MaxBits = (1 << 30) - 64;

        private FullFloat(ulong[]? big, ulong hi, ulong lo, int exp, uint ps)
        {
            _big = big; _hi = hi; _lo = lo; _exp = exp; _ps = ps;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint Pack(int bits, bool negative) => ((uint)(bits - D) << 2) | (negative ? 1u : 0u);

        // ---- reading the fields ----

        /// <summary>The precision in bits: where the results of this value's operations are rounded. At least 1.</summary>
        public int Precision => (int)(((_ps >> 2) + D) & 0x3FFFFFFF);

        private bool Negative => (_ps & 1) != 0;
        private bool IsSpecial => _big == null && _hi == 0;
        private bool IsZeroValue => _big == null && _hi == 0 && _lo == TagZero;
        private bool IsInfinityValue => _big == null && _hi == 0 && _lo == TagInfinity;
        private bool IsNaNValue => _big == null && _hi == 0 && _lo > TagInfinity;

        // the number of mantissa words of a finite non-zero value
        private int WordCount => _big != null ? _big.Length : _lo != 0 ? 2 : 1;

        private ulong Word(int i) => _big != null ? _big[i] : i == 0 ? _hi : _lo;

        // ---- building values ----

        private static FullFloat Special(ulong tag, bool negative, int bits) =>
            new FullFloat(null, 0, tag, 0, Pack(bits, negative));

        private static FullFloat MakeZero(bool negative, int bits) => Special(TagZero, negative, bits);
        private static FullFloat MakeInfinity(bool negative, int bits) => Special(TagInfinity, negative, bits);
        private static FullFloat MakeNaN(int bits) => Special(TagNaN, false, bits);

        // words: a canonical mantissa (the top bit of words[0] set, the last word not zero); taken, not copied
        private static FullFloat Build(bool negative, ulong[] words, long exponent, int bits)
        {
            Debug.Assert(words.Length > 0 && (words[0] & TopBit) != 0 && words[words.Length - 1] != 0);
            Debug.Assert(exponent >= MinExponent && exponent <= MaxExponent);
            uint ps = Pack(bits, negative);
            if (words.Length <= 2)
                return new FullFloat(null, words[0], words.Length == 2 ? words[1] : 0, (int)exponent, ps);
            return new FullFloat(words, 0, 0, (int)exponent, ps);
        }

        private FullFloat WithSign(bool negative) => new FullFloat(_big, _hi, _lo, _exp, (_ps & ~1u) | (negative ? 1u : 0u));

        // the same value at another precision; the caller knows it is representable there
        private FullFloat Repack(int bits) => new FullFloat(_big, _hi, _lo, _exp, Pack(bits, Negative));

        // ---- constants (all at the default precision) ----

        public static FullFloat Zero => default;
        public static FullFloat NegativeZero => MakeZero(true, D);
        public static FullFloat One => new FullFloat(null, TopBit, 0, 0, 0);
        public static FullFloat MinusOne => new FullFloat(null, TopBit, 0, 0, 1);
        /// <summary>The same value as <see cref="MinusOne"/>, under the name of the generic math interfaces.</summary>
        public static FullFloat NegativeOne => MinusOne;
        public static FullFloat NaN => MakeNaN(D);
        public static FullFloat PositiveInfinity => MakeInfinity(false, D);
        public static FullFloat NegativeInfinity => MakeInfinity(true, D);

        // ---- classification ----

        public static bool IsNaN(FullFloat value) => value.IsNaNValue;
        public static bool IsInfinity(FullFloat value) => value.IsInfinityValue;
        public static bool IsPositiveInfinity(FullFloat value) => value.IsInfinityValue && !value.Negative;
        public static bool IsNegativeInfinity(FullFloat value) => value.IsInfinityValue && value.Negative;
        public static bool IsFinite(FullFloat value) => !value.IsSpecial || value._lo == TagZero;
        /// <summary>True for +0 and -0.</summary>
        public bool IsZero => IsZeroValue;
        /// <summary>True for a value with the sign bit set: negative numbers, -0 and -∞ (false for NaN).</summary>
        public bool IsNegative => Negative && !IsNaNValue;
        public static bool IsPositive(FullFloat value) => !value.Negative && !value.IsNaNValue;

        /// <summary>-1, 0 or 1; ArithmeticException for NaN (as <see cref="Math.Sign(double)"/>).</summary>
        public int Sign
        {
            get
            {
                if (IsNaNValue) throw new ArithmeticException("Sign of NaN.");
                return IsZeroValue ? 0 : Negative ? -1 : 1;
            }
        }

        /// <summary>
        /// The exponent E of a finite non-zero value: the value is in [2^E, 2^(E+1)).
        /// (Zero, ∞ and NaN: stage 4 settles ILogB's conventions.)
        /// </summary>
        internal int Exponent => _exp;

        /// <summary>The bits needed for that many decimal digits: ceil(digits · log2 10).</summary>
        public static int BitsForDigits(int digits)
        {
            if (digits < 1) throw new ArgumentOutOfRangeException(nameof(digits));
            // floor(log2(10) · 2^60); digits · log2(10) is never an integer, so the ceiling is the floor
            // plus 1. The constant's error, digits · 2^-60 < 3e-10, is below the distance of
            // digits · log2(10) to an integer for every digits within the precision limit.
            ulong hi = FullHelper.BigMul((ulong)digits, 0x35269E12F346E2BFUL, out ulong lo);
            long bits = (long)((hi << 4) | (lo >> 60)) + 1;
            if (bits > MaxBits) throw new OverflowException("The precision exceeds FullFloat.MaxPrecision.");
            return (int)bits;
        }

        private static void CheckBits(int bits)
        {
            if (bits < 1) throw new ArgumentOutOfRangeException(nameof(bits), "The precision is at least 1 bit.");
            if (bits > MaxBits) throw new OverflowException("The precision exceeds FullFloat.MaxPrecision.");
        }

        private static void CheckMode(RoundingMode mode)
        {
            if ((uint)mode > (uint)RoundingMode.Ceiling) throw new ArgumentOutOfRangeException(nameof(mode));
        }

        /// <summary>The precision of a result of two operands: the larger of the two (rule N, design §4).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ResultPrecision(in FullFloat a, in FullFloat b)
        {
            int pa = a.Precision, pb = b.Precision;
            return pa > pb ? pa : pb;
        }

        // ---- the integer view: value = ±magnitude × 2^e (the slow core works on it) ----

        // a finite non-zero value only
        private FullInt Magnitude(out long e)
        {
            if (_big != null)
            {
                e = _exp - 64L * _big.Length + 1;
                return FullInt.FromWords(_big, WordOrder.MostSignificantFirst);
            }
            if (_lo == 0)
            {
                e = _exp - 63L;
                return new FullInt(_hi);
            }
            e = _exp - 127L;
            Span<ulong> w = stackalloc ulong[2];
            w[0] = _hi; w[1] = _lo;
            return FullInt.FromWords(w, WordOrder.MostSignificantFirst);
        }

        // a positive integer as a canonical mantissa: shifted left to set the top bit, trailing zero words dropped
        private static ulong[] Normalize(FullInt magnitude)
        {
            ulong[] w = magnitude.ToWords(WordOrder.MostSignificantFirst);
            int lz = FullHelper.LeadingZeroCount(w[0]);
            if (lz != 0)
            {
                for (int i = 0; i < w.Length - 1; i++) w[i] = (w[i] << lz) | (w[i + 1] >> (64 - lz));
                w[w.Length - 1] <<= lz;
            }
            int n = w.Length;
            while (n > 1 && w[n - 1] == 0) n--;
            if (n != w.Length) Array.Resize(ref w, n);
            return w;
        }

        /// <summary>
        /// ±(magnitude × 2^e), plus something positive below one unit of the magnitude when
        /// <paramref name="sticky"/>, rounded once to <paramref name="bits"/>. The single place where
        /// the slow core rounds and checks the exponent range. magnitude &gt; 0.
        /// </summary>
        private static FullFloat FromExact(bool negative, FullInt magnitude, long e, bool sticky, int bits, RoundingMode mode)
        {
            long len = magnitude.GetBitLength();
            if (sticky)
            {
                // the lost part becomes one more bit, far enough below the rounding position
                long grow = Math.Max(0, bits + 2L - len) + 1;
                magnitude = (magnitude << checked((int)grow)) + FullInt.One;
                e -= grow; len += grow;
            }
            long exactTop = len - 1 + e;            // the exact value is in [2^exactTop, 2^(exactTop+1))
            FullInt q = magnitude;
            long shift = len - bits;
            if (shift > 0)
            {
                // FullInt rounds by the sign of the value: the signed value goes in (Floor, Ceiling)
                q = FullInt.DivideByPow2(negative ? -magnitude : magnitude, checked((int)shift), mode);
                if (negative) q = -q;
                e += shift;
            }
            long top = q.GetBitLength() - 1 + e;    // after the rounding: a carry may have added 1
            if (top > MaxExponent) return Overflow(negative, bits, mode);
            if (top < MinExponent)
                return Underflow(negative, bits, mode, exactTop < MinExponent - 1L ? -1 : magnitude.IsPowerOfTwo ? 0 : 1);
            return Build(negative, Normalize(q), top, bits);
        }

        // beyond the largest number: ∞, or the largest finite number when the mode rounds toward zero on that side
        private static FullFloat Overflow(bool negative, int bits, RoundingMode mode)
        {
            bool towardZero = mode == RoundingMode.Down
                || (mode == RoundingMode.Floor && !negative)
                || (mode == RoundingMode.Ceiling && negative);
            return towardZero ? Largest(negative, bits) : MakeInfinity(negative, bits);
        }

        // below the smallest number 2^Emin (no subnormals): ±0 or the smallest number, by the mode.
        // againstHalf: the exact magnitude against half the smallest number (-1 below, 0 equal, 1 above).
        private static FullFloat Underflow(bool negative, int bits, RoundingMode mode, int againstHalf)
        {
            bool away;
            switch (mode)
            {
                case RoundingMode.Down: away = false; break;
                case RoundingMode.Up: away = true; break;
                case RoundingMode.Floor: away = negative; break;
                case RoundingMode.Ceiling: away = !negative; break;
                case RoundingMode.HalfUp: away = againstHalf >= 0; break;
                default: away = againstHalf > 0; break;      // HalfEven (zero is the even neighbour), HalfDown
            }
            return away ? Smallest(negative, bits) : MakeZero(negative, bits);
        }

        private static FullFloat Smallest(bool negative, int bits) =>
            new FullFloat(null, TopBit, 0, MinExponent, Pack(bits, negative));

        private static FullFloat Largest(bool negative, int bits)
        {
            int k = (bits + 63) / 64;
            var w = new ulong[k];
            for (int i = 0; i < k; i++) w[i] = ulong.MaxValue;
            int tail = bits - 64 * (k - 1);                 // the bits of the last word: 1..64
            if (tail < 64) w[k - 1] = ulong.MaxValue << (64 - tail);
            return Build(negative, w, MaxExponent, bits);
        }

        // the value at another precision, rounded when it has more bits than that
        private FullFloat RoundTo(bool negative, int bits, RoundingMode mode)
        {
            if (IsSpecial) return new FullFloat(null, 0, _lo, 0, Pack(bits, negative));
            if (bits >= 64L * WordCount) return new FullFloat(_big, _hi, _lo, _exp, Pack(bits, negative));
            FullInt m = Magnitude(out long e);
            return FromExact(negative, m, e, false, bits, mode);
        }

        /// <summary>The value at another precision: rounded by the mode when it does not fit, exact otherwise.</summary>
        public FullFloat WithPrecision(int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits); CheckMode(mode);
            return RoundTo(Negative, bits, mode);
        }

        // ---- test access (FullFloat.Tests is a friend) ----

        /// <summary>±(magnitude × 2^exponent) rounded to bits; magnitude ≥ 0 (zero gives a signed zero).</summary>
        internal static FullFloat FromParts(bool negative, FullInt magnitude, long exponent, int bits, RoundingMode mode = RoundingMode.HalfEven)
        {
            CheckBits(bits);
            if (magnitude.IsZero) return MakeZero(negative, bits);
            return FromExact(negative, magnitude, exponent, false, bits, mode);
        }

        /// <summary>A finite non-zero value as magnitude × 2^exponent with an odd magnitude (one form per value).</summary>
        internal (FullInt Magnitude, long Exponent) ToParts()
        {
            FullInt m = Magnitude(out long e);
            int tz = 0;
            ulong last = Word(WordCount - 1);
            while ((last & 1) == 0) { last >>= 1; tz++; }
            return (m >> tz, e + tz);
        }
    }
}
