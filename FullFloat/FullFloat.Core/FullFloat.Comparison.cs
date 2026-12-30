using System;

namespace FullNumerics
{
    // Equality, order and the hash are by value: the precision, the length and the form take no part.
    public readonly partial struct FullFloat
    {
        // the magnitudes of two values that are not NaN and not zero
        private static int CompareMagnitude(in FullFloat a, in FullFloat b)
        {
            if (a.IsSpecial || b.IsSpecial)                 // an infinity
                return a.IsSpecial ? (b.IsSpecial ? 0 : 1) : -1;
            if (a._exp != b._exp) return a._exp < b._exp ? -1 : 1;
            int ka = a.WordCount, kb = b.WordCount, k = ka > kb ? ka : kb;
            for (int i = 0; i < k; i++)
            {
                ulong wa = i < ka ? a.Word(i) : 0, wb = i < kb ? b.Word(i) : 0;
                if (wa != wb) return wa < wb ? -1 : 1;
            }
            return 0;
        }

        // neither is NaN; -0 equals +0
        private static int CompareOrdered(in FullFloat a, in FullFloat b)
        {
            int sa = a.IsZeroValue ? 0 : a.Negative ? -1 : 1;
            int sb = b.IsZeroValue ? 0 : b.Negative ? -1 : 1;
            if (sa != sb) return sa < sb ? -1 : 1;
            if (sa == 0) return 0;
            int m = CompareMagnitude(a, b);
            return sa > 0 ? m : -m;
        }

        public static bool operator ==(FullFloat a, FullFloat b) => !a.IsNaNValue && !b.IsNaNValue && CompareOrdered(a, b) == 0;
        public static bool operator !=(FullFloat a, FullFloat b) => !(a == b);
        public static bool operator <(FullFloat a, FullFloat b) => !a.IsNaNValue && !b.IsNaNValue && CompareOrdered(a, b) < 0;
        public static bool operator >(FullFloat a, FullFloat b) => !a.IsNaNValue && !b.IsNaNValue && CompareOrdered(a, b) > 0;
        public static bool operator <=(FullFloat a, FullFloat b) => !a.IsNaNValue && !b.IsNaNValue && CompareOrdered(a, b) <= 0;
        public static bool operator >=(FullFloat a, FullFloat b) => !a.IsNaNValue && !b.IsNaNValue && CompareOrdered(a, b) >= 0;

        /// <summary>By value, as <see cref="double.Equals(double)"/>: NaN equals NaN, -0 equals +0.</summary>
        public bool Equals(FullFloat other)
        {
            if (IsNaNValue || other.IsNaNValue) return IsNaNValue && other.IsNaNValue;
            return CompareOrdered(this, other) == 0;
        }

        public override bool Equals(object? obj) => obj is FullFloat other && Equals(other);

        /// <summary>The order of <see cref="double.CompareTo(double)"/>: NaN is below everything and equal to itself.</summary>
        public int CompareTo(FullFloat other)
        {
            if (IsNaNValue || other.IsNaNValue)
                return IsNaNValue ? (other.IsNaNValue ? 0 : -1) : 1;
            return CompareOrdered(this, other);
        }

        public int CompareTo(object? obj)
        {
            if (obj == null) return 1;
            if (obj is FullFloat other) return CompareTo(other);
            throw new ArgumentException("The object is not a FullFloat.", nameof(obj));
        }

        // ---- null (audit 2026-12-29, I22). A null literal converts to FullInt and from there to FullFloat,
        //      and that conversion throws: without these members x == null, x.Equals(null) and
        //      x.CompareTo(null) compile and throw. As double and decimal: a value never equals null,
        //      and null is below every value. Order (<) and arithmetic with a null FullInt still throw. ----

        public static bool operator ==(FullFloat left, FullInt? right) => right is not null && left == (FullFloat)right;
        public static bool operator !=(FullFloat left, FullInt? right) => !(left == right);
        public static bool operator ==(FullInt? left, FullFloat right) => right == left;
        public static bool operator !=(FullInt? left, FullFloat right) => !(right == left);

        /// <summary>False for null; otherwise equality by value with the integer.</summary>
        public bool Equals(FullInt? other) => other is not null && Equals((FullFloat)other);

        /// <summary>1 for null (null is below every value); otherwise the order against the integer.</summary>
        public int CompareTo(FullInt? other) => other is null ? 1 : CompareTo((FullFloat)other);

        // ---- the hash (design §3.1): the value modulo P = 2^61 - 1, without a division ----

        private const ulong P61 = (1UL << 61) - 1;

        private static ulong Fold61(ulong x)                // x mod P for any x, as a value in [0, P]
        {
            x = (x & P61) + (x >> 61);
            return x >= P61 ? x - P61 : x;
        }

        public override int GetHashCode()
        {
            if (IsSpecial)
            {
                if (_lo == TagZero) return 0;                               // both signs
                if (_lo == TagInfinity) return Negative ? -0x7F3A21C5 : 0x7F3A21C5;
                return 0x5EED0BAD;                                          // NaN
            }
            // M mod P: 2^64 ≡ 8, so each word folds in as h·8 + w (h < 2^61: h·8 does not overflow)
            ulong h = 0;
            int k = WordCount;
            for (int i = 0; i < k; i++) h = Fold61(Fold61(h << 3) + Fold61(Word(i)));
            // times 2^(E - 64k + 1): 2^61 ≡ 1, so a rotation of the 61 bits by the exponent mod 61
            long e = (_exp - 64L * k + 1) % 61;
            int r = (int)(e < 0 ? e + 61 : e);
            if (r != 0) h = Fold61(((h << r) & P61) | (h >> (61 - r)));
            if (Negative && h != 0) h = P61 - h;
            return (int)h ^ (int)(h >> 32);
        }
    }
}
