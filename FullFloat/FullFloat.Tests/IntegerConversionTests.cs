using System.Numerics;

namespace FullNumerics.FloatTests;

/// <summary>
/// The explicit conversions to integer types (audit 2026-12-29, I21): the integer part, truncated
/// toward zero; OverflowException for NaN, ∞ and a value out of the target's range, as FullInt and
/// FullDecimal. The reference is BigInteger on the exact value m × 2^e.
/// </summary>
[TestClass]
public class IntegerConversionTests
{
    private static BigInteger Big(FullInt x) => BigInteger.Parse(x.ToString(), System.Globalization.CultureInfo.InvariantCulture);

    private static void Check<T>(BigInteger want, BigInteger min, BigInteger max, Func<T> convert, Func<T, BigInteger> widen, string what)
    {
        if (want < min || want > max)
        {
            Assert.ThrowsException<OverflowException>(() => convert(), what);
            return;
        }
        Assert.AreEqual(want, widen(convert()), what);
    }

    private static void CheckAll(FullFloat x, BigInteger want, string what)
    {
        Check(want, sbyte.MinValue, sbyte.MaxValue, () => (sbyte)x, v => v, what);
        Check(want, byte.MinValue, byte.MaxValue, () => (byte)x, v => v, what);
        Check(want, short.MinValue, short.MaxValue, () => (short)x, v => v, what);
        Check(want, ushort.MinValue, ushort.MaxValue, () => (ushort)x, v => v, what);
        Check(want, char.MinValue, char.MaxValue, () => (char)x, v => v, what);
        Check(want, int.MinValue, int.MaxValue, () => (int)x, v => v, what);
        Check(want, uint.MinValue, uint.MaxValue, () => (uint)x, v => v, what);
        Check(want, long.MinValue, long.MaxValue, () => (long)x, v => v, what);
        Check(want, ulong.MinValue, ulong.MaxValue, () => (ulong)x, v => v, what);
        bool wide = IntPtr.Size == 8;
        Check(want, wide ? long.MinValue : int.MinValue, wide ? long.MaxValue : int.MaxValue, () => (nint)x, v => (long)v, what);
        Check(want, 0, wide ? ulong.MaxValue : uint.MaxValue, () => (nuint)x, v => (ulong)v, what);
#if NET8_0_OR_GREATER
        Check(want, (BigInteger)Int128.MinValue, (BigInteger)Int128.MaxValue, () => (Int128)x, v => (BigInteger)v, what);
        Check(want, 0, (BigInteger)UInt128.MaxValue, () => (UInt128)x, v => (BigInteger)v, what);
#endif
        Assert.AreEqual(want, Big((FullInt)x), what);
    }

    [TestMethod]
    public void TheIntegerPartTruncatedTowardZero()
    {
        var rng = new Random(20261230);
        int[] lengths = { 1, 2, 7, 8, 15, 16, 31, 32, 33, 53, 63, 64, 65, 100, 127, 128, 129, 200, 400 };
        for (int i = 0; i < 60000; i++)
        {
            int len = lengths[rng.Next(lengths.Length)];
            BigInteger m = BigInteger.One << (len - 1);
            for (int b = 0; b < len - 1; b++)
                if (rng.Next(2) == 0) m |= BigInteger.One << b;
            switch (rng.Next(6))
            {
                case 0: m = BigInteger.One << (len - 1); break;                 // a power of two
                case 1: m = (BigInteger.One << len) - 1; break;                 // all ones
            }
            // the top bit of the value near the limits of the types, or anywhere
            int top = rng.Next(3) == 0 ? rng.Next(-70, 300) : new[] { -1, 0, 6, 7, 8, 14, 15, 16, 30, 31, 32, 62, 63, 64, 126, 127, 128 }[rng.Next(17)];
            int e = top - (len - 1);
            bool negative = rng.Next(2) == 0;
            FullFloat x = FullFloat.FromParts(negative, FullInt.Parse(m.ToString()), e, Math.Max(len, 1));
            BigInteger want = e >= 0 ? m << e : m >> -e;
            if (negative) want = -want;
            CheckAll(x, want, $"{(negative ? "-" : "")}{m} * 2^{e}");
        }
    }

    [TestMethod]
    public void TheEndsOfEveryType()
    {
        foreach (BigInteger edge in new BigInteger[] {
            sbyte.MinValue, sbyte.MaxValue, byte.MaxValue, short.MinValue, short.MaxValue, ushort.MaxValue,
            int.MinValue, int.MaxValue, uint.MaxValue, long.MinValue, long.MaxValue, ulong.MaxValue,
            -(BigInteger.One << 127), (BigInteger.One << 127) - 1, (BigInteger.One << 128) - 1, 0 })
            foreach (int step in new[] { -1, 0, 1 })
            {
                BigInteger v = edge + step;
                FullFloat x = FullInt.Parse(v.ToString());
                CheckAll(x, v, v.ToString());
                // the same with a fraction: toward zero
                FullFloat withHalf = FullFloat.Add(x, (FullFloat)(v < 0 ? -0.5 : 0.5), 200);     // 200 bits: the sum is exact
                CheckAll(withHalf, v, v + " and a half");
                FullFloat almostNext = FullFloat.Add(x, (FullFloat)(v < 0 ? -0.999 : 0.999), 200);
                CheckAll(almostNext, v, v + " and 0.999");
            }
        Assert.AreEqual(1152921504606846977L, (long)(FullFloat)((FullInt.One << 60) + 1));   // through double: ...976
        Assert.AreEqual(0, (int)(FullFloat)(-0.75));
        Assert.AreEqual(0UL, (ulong)(FullFloat)(-0.75));
        Assert.AreEqual(0, (int)FullFloat.NegativeZero);
        Assert.AreEqual(2, (int)(FullFloat)2.7);
        Assert.AreEqual(-2, (int)(FullFloat)(-2.7));
    }

    [TestMethod]
    public void NaNAndInfinityThrow()
    {
        foreach (FullFloat x in new[] { FullFloat.NaN, FullFloat.PositiveInfinity, FullFloat.NegativeInfinity })
        {
            Assert.ThrowsException<OverflowException>(() => (sbyte)x);
            Assert.ThrowsException<OverflowException>(() => (byte)x);
            Assert.ThrowsException<OverflowException>(() => (short)x);
            Assert.ThrowsException<OverflowException>(() => (ushort)x);
            Assert.ThrowsException<OverflowException>(() => (char)x);
            Assert.ThrowsException<OverflowException>(() => (int)x);
            Assert.ThrowsException<OverflowException>(() => (uint)x);
            Assert.ThrowsException<OverflowException>(() => (long)x);
            Assert.ThrowsException<OverflowException>(() => (ulong)x);
            Assert.ThrowsException<OverflowException>(() => (nint)x);
            Assert.ThrowsException<OverflowException>(() => (nuint)x);
#if NET8_0_OR_GREATER
            Assert.ThrowsException<OverflowException>(() => (Int128)x);
            Assert.ThrowsException<OverflowException>(() => (UInt128)x);
#endif
            Assert.ThrowsException<OverflowException>(() => (FullInt)x);
        }
        // a huge value: no allocation proportional to the exponent before the range check
        FullFloat huge = FullFloat.FromParts(false, FullInt.One, 1L << 29, 64);
        Assert.ThrowsException<OverflowException>(() => (long)huge);
        Assert.AreEqual(0L, (long)FullFloat.FromParts(false, FullInt.One, -(1L << 29), 64));
    }
}
