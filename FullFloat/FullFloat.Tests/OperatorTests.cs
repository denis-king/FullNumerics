using System.Globalization;

namespace FullNumerics.FloatTests;

/// <summary>
/// The mixed operators (design §5): the compile-only matrix {every integer type, Int128, float,
/// double, decimal, FullInt} × {+ − × ÷, the comparisons}, arithmetic with decimal against an
/// exact computation at a large precision, comparisons with double and decimal.
/// </summary>
[TestClass]
public class OperatorTests
{
    private static string Show(FullFloat x) => VectorTests.Show(x);

    private static ulong Next64(Random rng) => ((ulong)(uint)rng.Next() << 33) ^ ((ulong)(uint)rng.Next() << 11) ^ (uint)rng.Next();

    // every pairing compiles without a cast and without ambiguity, and keeps x's precision
    [TestMethod]
    public void TheMatrixCompiles()
    {
        FullFloat x = ((FullFloat)6).WithPrecision(24);
        sbyte i8 = 2; byte u8 = 2; short i16 = 2; ushort u16 = 2; int i32 = 2; uint u32 = 2; long i64 = 2; ulong u64 = 2;
        nint ni = 2; nuint nu = 2; char ch = (char)2; decimal dec = 2m;
        var fi = new FullInt(2);
        var results = new List<FullFloat>
        {
            x + dec, x - dec, x * dec, x / dec, dec + x, dec - x, dec * x, dec / x,
            x + 2m, x - 2.0m, x * 2m, x / 2m, 2m + x, 2m - x, 2m * x, 2m / x,
            x + u32, x - u32, x * u32, x / u32, u32 + x, u32 - x, u32 * x, u32 / x,
            x + u16, x - u16, x * u16, x / u16, u16 + x, u16 - x, u16 * x, u16 / x,
            x + u8, x - u8, x * u8, x / u8, u8 + x, u8 - x, u8 * x, u8 / x,
            x + ch, x - ch, x * ch, x / ch, ch + x, ch - x, ch * x, ch / x,
            x + nu, x - nu, x * nu, x / nu, nu + x, nu - x, nu * x, nu / x,
            x + ni, x - ni, x * ni, x / ni, ni + x, ni - x, ni * x, ni / x,
            x + i8, x - i8, x * i8, x / i8, i8 + x, i8 - x, i8 * x, i8 / x,
            x + i16, x - i16, x * i16, x / i16, i16 + x, i16 - x, i16 * x, i16 / x,
            x + i32, x - i32, x * i32, x / i32, i32 + x, i32 - x, i32 * x, i32 / x,
            x + i64, x - i64, x * i64, x / i64, i64 + x, i64 - x, i64 * x, i64 / x,
            x + u64, x - u64, x * u64, x / u64, u64 + x, u64 - x, u64 * x, u64 / x,
            x + fi, x - fi, x * fi, x / fi, fi + x, fi - x, fi * x, fi / x,
            x + 2, x - 2, x * 2, x / 2, 2 + x, 2 - x, 2 * x, 2 / x,
            x + 2u, x - 2L, x * 2UL, x / 2U, 2u + x, 2L - x, 2UL * x, 2U / x,
        };
#if NET8_0_OR_GREATER
        Int128 i128 = 2; UInt128 u128 = 2;
        results.AddRange(new[]
        {
            x + i128, x - i128, x * i128, x / i128, i128 + x, i128 - x, i128 * x, i128 / x,
            x + u128, x - u128, x * u128, x / u128, u128 + x, u128 - x, u128 * x, u128 / x,
        });
#endif
        string[] expected = { "0x1p+3", "0x1p+2", "0x1.8p+3", "0x1.8p+1", "0x1p+3", "-0x1p+2", "0x1.8p+3", "0x1.555556p-2" };
        for (int i = 0; i < results.Count; i++)
        {
            Assert.AreEqual(24, results[i].Precision, "entry " + i);
            Assert.AreEqual(expected[i % 8], results[i].ToString(), "entry " + i);
        }

        // comparisons, both orders, every type
        bool all =
            x == 6 && 6 == x && x != 7 && 7 != x && x < 7 && 5 < x && x <= 6 && 6 <= x && x > 5 && 7 > x && x >= 6 && 6 >= x
            && x > i8 && i8 < x && x > u8 && u8 < x && x > i16 && i16 < x && x > u16 && u16 < x && x > i32 && i32 < x
            && x > u32 && u32 < x && x > i64 && i64 < x && x > u64 && u64 < x && x > ni && ni < x && x > nu && nu < x
            && x > ch && ch < x && x != i8 && x != u64 && !(x == u32) && x >= i16 && u16 <= x
            && x > fi && fi < x && x == new FullInt(6) && new FullInt(6) == x && x != fi
            && x > dec && dec < x && x == 6m && 6.0m == x && x != dec && x >= 6m && x <= 6.00m && 6.1m > x && x < 6.1m
            && x > 2.0 && 2.0 < x && x == 6.0 && 6.0 == x && x != 6.5 && x <= 6.0 && x >= 6.0 && x < 6.5 && 6.5 > x
            && x > 2.0f && 2.0f < x && x == 6.0f && x != 6.5f
            && x < 7u && x > 5L && x <= 6UL;
        Assert.IsTrue(all);
#if NET8_0_OR_GREATER
        Assert.IsTrue(x == (Int128)6 && x < (UInt128)7 && (Int128)5 < x && x != (UInt128)5);
#endif
    }

    // ---- decimal: the exact decimal value, one rounding at x's precision ----

    private static (FullInt Unscaled, FullInt Ten) Parts(decimal d)
    {
        int[] b = decimal.GetBits(d);
        int scale = (b[3] >> 16) & 0xFF;
        FullInt m = (new FullInt((uint)b[2]) << 64) + (new FullInt((uint)b[1]) << 32) + new FullInt((uint)b[0]);
        return (b[3] < 0 ? -m : m, FullInt.Pow(new FullInt(10), scale));
    }

    private static decimal RandomDecimal(Random rng)
    {
        switch (rng.Next(10))
        {
            case 0: return new[] { 0.1m, 0.5m, 0.25m, 1m, -1m, 3m, 0.3m, 1e-28m, decimal.MaxValue, decimal.MinValue, 0.000m, 12345.6789m, -0.75m }[rng.Next(13)];
            case 1: return new decimal(rng.Next(1, 1000), 0, 0, rng.Next(2) == 0, (byte)rng.Next(0, 29));
            case 2: return new decimal(1 << rng.Next(0, 31), 0, 0, rng.Next(2) == 0, (byte)rng.Next(0, 5));       // often a binary fraction
            default: return new decimal(rng.Next(), rng.Next(3) == 0 ? 0 : rng.Next(), rng.Next(3) == 0 ? 0 : rng.Next(), rng.Next(2) == 0, (byte)rng.Next(0, 29));
        }
    }

    private static FullFloat RandomValue(Random rng, int spread)
    {
        int len = rng.Next(4) == 0 ? rng.Next(1, 6) : rng.Next(1, 260);
        FullInt m = FullInt.One;
        for (int i = 0; i < len; i += 64) m = (m << 64) + new FullInt(Next64(rng));
        m >>= (int)(m.GetBitLength() - len);
        if (rng.Next(6) == 0) m = FullInt.One << (len - 1);
        int bits = rng.Next(3) == 0 ? rng.Next(1, 40) : rng.Next(1, 300);
        return FullFloat.FromParts(rng.Next(2) == 0, m, rng.Next(-spread, spread + 1) - len, Math.Max(bits, len)).WithPrecision(bits);
    }

    private static void CheckDecimal(FullFloat x, decimal d, int exactBits)
    {
        var (m, ten) = Parts(d);
        int bits = x.Precision;
        FullFloat big = x.WithPrecision(exactBits);
        FullFloat scaled = big * ten;                                   // exact at exactBits
        string what = x + " , " + d.ToString(CultureInfo.InvariantCulture);
        // x op d as an exact numerator over an exact denominator, one rounding
        Assert.AreEqual(Show(FullFloat.Divide(scaled + m, (FullFloat)ten, bits)), Show(x + d), "+ " + what);
        Assert.AreEqual(Show(FullFloat.Divide(scaled + m, (FullFloat)ten, bits)), Show(d + x), "+ reversed " + what);
        Assert.AreEqual(Show(FullFloat.Divide(scaled - m, (FullFloat)ten, bits)), Show(x - d), "- " + what);
        Assert.AreEqual(Show(FullFloat.Divide(m - scaled, (FullFloat)ten, bits)), Show(d - x), "- reversed " + what);
        Assert.AreEqual(Show(FullFloat.Divide(big * m, (FullFloat)ten, bits)), Show(x * d), "* " + what);
        Assert.AreEqual(Show(FullFloat.Divide(big * m, (FullFloat)ten, bits)), Show(d * x), "* reversed " + what);
        if (!m.IsZero)
        {
            Assert.AreEqual(Show(FullFloat.Divide(scaled, (FullFloat)m, bits)), Show(x / d), "/ " + what);
            Assert.AreEqual(Show(FullFloat.Divide(((FullFloat)m).WithPrecision(exactBits), scaled, bits)), Show(d / x), "/ reversed " + what);
        }
        Assert.AreEqual(bits, (x + d).Precision);
        Assert.AreEqual(bits, (d / x).Precision);
        // the order, from the exact difference
        int order = (scaled - m).Sign;
        Assert.AreEqual(order == 0, x == d, "== " + what);
        Assert.AreEqual(order == 0, d == x, "== " + what);
        Assert.AreEqual(order != 0, x != d, "!= " + what);
        Assert.AreEqual(order != 0, d != x, "!= " + what);
        Assert.AreEqual(order < 0, x < d, "< " + what);
        Assert.AreEqual(order > 0, d < x, "< reversed " + what);
        Assert.AreEqual(order > 0, x > d, "> " + what);
        Assert.AreEqual(order < 0, d > x, "> reversed " + what);
        Assert.AreEqual(order <= 0, x <= d, "<= " + what);
        Assert.AreEqual(order >= 0, d <= x, "<= reversed " + what);
        Assert.AreEqual(order >= 0, x >= d, ">= " + what);
        Assert.AreEqual(order <= 0, d >= x, ">= reversed " + what);
    }

    [TestMethod]
    public void DecimalOperandsAreExactDecimalValues()
    {
        var rng = new Random(8);
        for (int i = 0; i < 20000; i++) CheckDecimal(RandomValue(rng, 150), RandomDecimal(rng), 1400);
        // x a near-exact decimal: ties and cancellation
        for (int i = 0; i < 5000; i++)
        {
            decimal d = RandomDecimal(rng);
            int bits = rng.Next(1, 200);
            FullFloat x = FullFloat.FromDecimal(d, bits, (RoundingMode)rng.Next(7));
            if (x.IsZero) continue;
            CheckDecimal(rng.Next(2) == 0 ? x : -x, d, 1400);
        }
    }

    [TestMethod]
    public void DecimalAgainstFarValues()
    {
        var rng = new Random(9);
        for (int i = 0; i < 60; i++)
        {
            FullFloat x = RandomValue(rng, 20);
            FullFloat far = FullFloat.FromParts(x.IsNegative, x.ToParts().Magnitude, x.ToParts().Exponent + (rng.Next(2) == 0 ? 100000 : -100000) + rng.Next(-300, 300), x.Precision);
            CheckDecimal(far, RandomDecimal(rng), 400000);
        }
        // beyond any exact check: only the direction of a far term matters
        FullFloat huge = FullFloat.FromParts(false, FullInt.One, FullFloat.MaxExponent, 64);
        FullFloat tiny = FullFloat.FromParts(false, FullInt.One, FullFloat.MinExponent, 64);
        Assert.AreEqual("0x1p+1073741822", (huge + 0.1m).ToString());
        Assert.AreEqual("0x1p+1073741822", (huge - 0.1m).ToString());
        Assert.AreEqual("0x1p-1", (tiny + 0.5m).ToString());
        Assert.AreEqual("0x1p-1", (0.5m - tiny).ToString());
        Assert.AreEqual(Show(FullFloat.FromDecimal(0.1m, 64)), Show(tiny + 0.1m));
        Assert.AreEqual(Show(FullFloat.FromDecimal(0.1m, 64)), Show(0.1m - tiny));
        Assert.IsTrue(huge > decimal.MaxValue && tiny < 1e-28m && -huge < decimal.MinValue && tiny > 0m && -tiny < 0m && tiny != 0m);
    }

    [TestMethod]
    public void DecimalWithSpecialValues()
    {
        FullFloat nan = FullFloat.NaN, inf = FullFloat.PositiveInfinity, zero = FullFloat.Zero, x = ((FullFloat)3).WithPrecision(40);
        Assert.IsTrue(FullFloat.IsNaN(nan + 0.1m) && FullFloat.IsNaN(0.1m * nan) && FullFloat.IsNaN(nan / 0.1m) && FullFloat.IsNaN(0.1m - nan));
        Assert.AreEqual("Infinity", (inf + 0.1m).ToString());
        Assert.AreEqual("-Infinity", (0.1m - inf).ToString());
        Assert.AreEqual("-Infinity", (inf * -0.1m).ToString());
        Assert.AreEqual("-Infinity", (inf / -0.1m).ToString());
        Assert.AreEqual("-0", (-0.1m / inf).ToString());
        Assert.IsTrue(FullFloat.IsNaN(inf * 0m));
        Assert.IsTrue(FullFloat.IsNaN(zero / 0m));
        Assert.IsTrue(FullFloat.IsNaN(0m / zero));
        Assert.AreEqual("Infinity", (x / 0m).ToString());
        Assert.AreEqual("-Infinity", (-x / 0m).ToString());
        Assert.AreEqual("Infinity", (0.1m / zero).ToString());
        Assert.AreEqual("0", (zero * 0.1m).ToString());
        Assert.AreEqual("-0", (zero * -0.1m).ToString());
        Assert.AreEqual("0", (zero / 0.1m).ToString());
        Assert.AreEqual("0x1.8p+1", (x + 0m).ToString());
        Assert.AreEqual("0", (zero + 0m).ToString());
        Assert.AreEqual(Show(FullFloat.FromDecimal(0.1m, 128)), Show(zero + 0.1m));
        Assert.AreEqual(Show(FullFloat.FromDecimal(-0.1m, 128)), Show(zero - 0.1m));
        Assert.AreEqual("0", (FullFloat.FromDecimal(0.5m, 30) - 0.5m).ToString());
        Assert.AreEqual(40, (x * 0.1m).Precision);
        Assert.IsFalse(nan == 0.1m || nan < 0.1m || nan > 0.1m || nan <= 0.1m || nan >= 0.1m || 0.1m == nan || 0.1m < nan);
        Assert.IsTrue(nan != 0.1m && 0.1m != nan);
        Assert.IsTrue(inf > decimal.MaxValue && -inf < decimal.MinValue && zero == 0m && FullFloat.NegativeZero == 0m);
    }

    [TestMethod]
    public void FromDecimalRoundsOnce()
    {
        Assert.AreEqual(Show(FullFloat.Divide(FullFloat.One, (FullFloat)10, 128)), Show(FullFloat.FromDecimal(0.1m, 128)));
        Assert.AreEqual("0x1." + new string('9', 31) + "ap-4", FullFloat.FromDecimal(0.1m, 128).ToString());
        Assert.AreEqual(0.1, (double)FullFloat.FromDecimal(0.1m, 53));
        Assert.AreEqual(1000, FullFloat.FromDecimal(0.1m, 1000).Precision);
        Assert.AreEqual("0x1.8p-1", FullFloat.FromDecimal(0.75m, 2).ToString());
        Assert.AreEqual("0x1p+0", FullFloat.FromDecimal(0.75m, 1).ToString());
        Assert.AreEqual("0x1p-1", FullFloat.FromDecimal(0.75m, 1, RoundingMode.Down).ToString());
        Assert.AreEqual("-0x1p-1", FullFloat.FromDecimal(-0.75m, 1, RoundingMode.Ceiling).ToString());
        Assert.AreEqual("0", FullFloat.FromDecimal(0m, 5).ToString());
        var rng = new Random(10);
        for (int i = 0; i < 5000; i++)
        {
            decimal d = RandomDecimal(rng);
            var (m, ten) = Parts(d);
            int bits = rng.Next(1, 200);
            var mode = (RoundingMode)rng.Next(7);
            Assert.AreEqual(Show(FullFloat.Divide((FullFloat)m, (FullFloat)ten, bits, mode)), Show(FullFloat.FromDecimal(d, bits, mode)));
        }
        // x * 0.1m is one tenth of x at any precision; x * (FullFloat)0.1 is not
        FullFloat x = ((FullFloat)3).WithPrecision(1000);
        Assert.AreEqual(Show(FullFloat.Divide(x, (FullFloat)10, 1000) ), Show(x * 0.1m));
        Assert.AreNotEqual(Show(x * 0.1m), Show(x * (FullFloat)0.1));
    }

    // ---- double: exact comparisons, as double compares ----

    [TestMethod]
    public void ComparisonsWithDouble()
    {
        double[] values =
        {
            double.NaN, double.NegativeInfinity, -double.MaxValue, -3.5, -1, -0.1, -double.Epsilon, -0.0, 0.0,
            double.Epsilon, 2.2250738585072014e-308, 0.1, 0.5, 1, 1.0000000000000002, 3.5, double.MaxValue, double.PositiveInfinity,
        };
        foreach (double p in values)
            foreach (double q in values)
            {
                FullFloat x = (FullFloat)p, y = (FullFloat)q;
                string what = p.ToString("R", CultureInfo.InvariantCulture) + " ? " + q.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(p == q, x == q, what); Assert.AreEqual(p == q, p == y, what);
                Assert.AreEqual(p != q, x != q, what); Assert.AreEqual(p != q, p != y, what);
                Assert.AreEqual(p < q, x < q, what); Assert.AreEqual(p < q, p < y, what);
                Assert.AreEqual(p <= q, x <= q, what); Assert.AreEqual(p <= q, p <= y, what);
                Assert.AreEqual(p > q, x > q, what); Assert.AreEqual(p > q, p > y, what);
                Assert.AreEqual(p >= q, x >= q, what); Assert.AreEqual(p >= q, p >= y, what);
            }
        // nothing is rounded: one tenth at 200 bits is not the double 0.1, and lies below it
        FullFloat tenth = FullFloat.FromDecimal(0.1m, 200);
        Assert.IsTrue(tenth != 0.1 && tenth < 0.1 && 0.1 > tenth && (FullFloat)0.1 == 0.1);
        // and it is not one tenth either: the binary value is a hair off the decimal one
        Assert.IsTrue(tenth != 0.1m && FullFloat.FromDecimal(0.1m, 200, RoundingMode.Down) < 0.1m && FullFloat.FromDecimal(0.1m, 200, RoundingMode.Up) > 0.1m);
        Assert.IsTrue(FullFloat.FromDecimal(0.375m, 200) == 0.375m && (FullFloat)0.375 == 0.375m);
        // a float operand widens to double exactly
        Assert.IsTrue((FullFloat)0.1f == 0.1f && (FullFloat)0.1f != 0.1 && tenth < 0.1f);
        // integers beyond 2^53 compare exactly (through long, not through double)
        FullFloat big = (FullFloat)((1L << 60) + 1);
        Assert.IsTrue(big == (1L << 60) + 1 && big > (1L << 60) && big != (double)(1L << 60) && big > 1152921504606846976.0);
        Assert.IsTrue((FullFloat)ulong.MaxValue == ulong.MaxValue && (FullFloat)ulong.MaxValue < 18446744073709551616.0);
    }

    [TestMethod]
    public void ADecimalZeroIsPositiveWhateverItsSignBit()
    {
        decimal nz = Math.Round(-0.4m);                    // a zero with the sign bit set
        Assert.IsTrue(decimal.GetBits(nz)[3] < 0 && nz == 0m);
        FullFloat one = FullFloat.One, minusOne = FullFloat.NegativeOne;
        foreach (decimal z in new[] { nz, -0.0m, decimal.Negate(0m), 0m, 0.000m })
        {
            Assert.IsTrue(FullFloat.IsPositiveInfinity(one / z));
            Assert.IsTrue(FullFloat.IsNegativeInfinity(minusOne / z));
            Assert.AreEqual("0", (one * z).ToString());
            Assert.AreEqual("-0", (minusOne * z).ToString());
            Assert.AreEqual("0", (z * one).ToString());
            Assert.AreEqual("0", (z / one).ToString());
            Assert.AreEqual("-0", (z / minusOne).ToString());
            Assert.AreEqual("0", (FullFloat.Zero + z).ToString());
            Assert.AreEqual("0", (z + FullFloat.NegativeZero).ToString());
            Assert.AreEqual("-0", (FullFloat.NegativeZero - z).ToString());
            Assert.AreEqual("0", (z - FullFloat.Zero).ToString());
            Assert.AreEqual("0", FullFloat.FromDecimal(z, 64).ToString());
            Assert.IsTrue(FullFloat.IsNaN(FullFloat.Zero / z));
        }
    }

    [TestMethod]
    public void NullIsNotAValueAndIsBelowEveryValue()
    {
#pragma warning disable CS8073, CS0472   // "always false": the point of the test
        FullInt? none = null;
        FullInt seven = new FullInt(7);
        foreach (FullFloat x in new[] { FullFloat.One, FullFloat.Zero, FullFloat.NegativeInfinity, FullFloat.NaN, (FullFloat)7 })
        {
            Assert.IsFalse(x.Equals(null));
            Assert.IsFalse(x.Equals(none));
            Assert.IsFalse(x.Equals((object?)null));
            Assert.AreEqual(1, x.CompareTo(null));
            Assert.AreEqual(1, x.CompareTo(none));
            Assert.AreEqual(1, ((IComparable)x).CompareTo(null));
            Assert.IsFalse(x == null);
            Assert.IsTrue(x != null);
            Assert.IsFalse(null == x);
            Assert.IsTrue(null != x);
            Assert.IsFalse(x == none);
            Assert.IsTrue(none != x);
        }
        // a FullInt that is there compares by value, as before
        FullFloat s = 7;
        Assert.IsTrue(s == seven && seven == s && !(s != seven) && s.Equals(seven) && s.CompareTo(seven) == 0);
        Assert.IsTrue(FullFloat.One != seven && FullFloat.One.CompareTo(seven) < 0 && !FullFloat.One.Equals(seven));
        Assert.IsFalse(FullFloat.NaN == seven);
        Assert.IsTrue(FullFloat.NaN != seven);
        // order and arithmetic with a missing number stay an error
        Assert.ThrowsException<ArgumentNullException>(() => s < none!);
        Assert.ThrowsException<ArgumentNullException>(() => s + none!);
#pragma warning restore CS8073, CS0472
    }

    // the family's names: FullInt and FullDecimal have x.Sign, x.IsZero, x.IsNegative and MinusOne
    [TestMethod]
    public void SignPropertiesAndMinusOneAreTheFamilys()
    {
        FullFloat three = 3, minus = -3;
        Assert.AreEqual(1, three.Sign);
        Assert.AreEqual(-1, minus.Sign);
        Assert.AreEqual(0, FullFloat.Zero.Sign);
        Assert.AreEqual(0, FullFloat.NegativeZero.Sign);
        Assert.AreEqual(1, FullFloat.PositiveInfinity.Sign);
        Assert.AreEqual(-1, FullFloat.NegativeInfinity.Sign);
        Assert.ThrowsException<ArithmeticException>(() => FullFloat.NaN.Sign);

        Assert.IsTrue(FullFloat.Zero.IsZero && FullFloat.NegativeZero.IsZero && default(FullFloat).IsZero);
        Assert.IsFalse(three.IsZero || FullFloat.NaN.IsZero || FullFloat.PositiveInfinity.IsZero);

        Assert.IsTrue(minus.IsNegative && FullFloat.NegativeZero.IsNegative && FullFloat.NegativeInfinity.IsNegative);
        Assert.IsFalse(three.IsNegative || FullFloat.Zero.IsNegative || FullFloat.NaN.IsNegative);

        Assert.AreEqual(FullFloat.NegativeOne, FullFloat.MinusOne);
        Assert.AreEqual(-FullFloat.One, FullFloat.MinusOne);
        Assert.AreEqual(-1, FullFloat.MinusOne.Sign);

        // the parameter names are the family's too
        Assert.AreEqual((FullFloat)5, FullFloat.Add(left: three, right: 2));
        Assert.AreEqual((FullFloat)2, FullFloat.Sqrt(value: 4));
        Assert.AreEqual((FullFloat)7, FullFloat.FusedMultiplyAdd(left: three, right: 2, addend: 1));
    }
}
