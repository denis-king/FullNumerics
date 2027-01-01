using System.Globalization;

namespace FullNumerics.FloatTests;

/// <summary>
/// Stage 1: what the vectors do not cover. The precision rule (design §4: no MPFR counterpart,
/// the expectations are written by hand in terms of DefaultPrecision), the conversions, order,
/// equality and the hash, and double as a differential reference.
/// </summary>
[TestClass]
public class CoreTests
{
    private static readonly int D = FullFloat.DefaultPrecision;

    private static FullFloat At(long value, int bits) => ((FullFloat)value).WithPrecision(bits);

    private static string Show(FullFloat x) => VectorTests.Show(x);

    // ---- the layout and the special values ----

    [TestMethod]
    public void DefaultIsPositiveZeroAtTheDefaultPrecision()
    {
        FullFloat x = default;
        Assert.IsTrue(x.IsZero);
        Assert.IsFalse(x.IsNegative);
        Assert.AreEqual(128, D);
        Assert.AreEqual(D, x.Precision);
        Assert.AreEqual("0", x.ToString());
        // a reference and 24 bytes of fields: 32 bytes in a 64-bit process, 28 in a 32-bit one
        Assert.AreEqual(24 + IntPtr.Size, System.Runtime.CompilerServices.Unsafe.SizeOf<FullFloat>());
    }

    [TestMethod]
    public void SpecialValuesAsDouble()
    {
        FullFloat one = FullFloat.One, zero = FullFloat.Zero;
        Assert.IsTrue(FullFloat.IsPositiveInfinity(one / zero));
        Assert.IsTrue(FullFloat.IsNegativeInfinity(-one / zero));
        Assert.IsTrue(FullFloat.IsNegativeInfinity(one / FullFloat.NegativeZero));
        Assert.IsTrue(FullFloat.IsNaN(zero / zero));
        Assert.IsTrue(FullFloat.IsNaN(FullFloat.Sqrt(-one)));
        Assert.IsTrue(FullFloat.IsNaN(FullFloat.PositiveInfinity - FullFloat.PositiveInfinity));
        Assert.IsTrue(FullFloat.IsNaN(FullFloat.PositiveInfinity * zero));
        Assert.AreEqual("-0", FullFloat.Sqrt(FullFloat.NegativeZero).ToString());
        Assert.AreEqual("0", (one - one).ToString());
        Assert.AreEqual("-0", FullFloat.Subtract(one, one, RoundingMode.Floor).ToString());
        Assert.AreEqual("-0", (FullFloat.NegativeZero + FullFloat.NegativeZero).ToString());
        Assert.AreEqual("0", (FullFloat.NegativeZero + zero).ToString());

        Assert.IsFalse(FullFloat.NaN == FullFloat.NaN);
        Assert.IsTrue(FullFloat.NaN != FullFloat.NaN);
        Assert.IsTrue(FullFloat.NaN.Equals(FullFloat.NaN));
        Assert.IsTrue(FullFloat.NegativeZero == zero);
        Assert.IsTrue(FullFloat.NegativeZero.Equals(zero));
        Assert.AreEqual(zero.GetHashCode(), FullFloat.NegativeZero.GetHashCode());
        Assert.IsFalse(FullFloat.IsFinite(FullFloat.NaN));
        Assert.IsFalse(FullFloat.IsFinite(FullFloat.PositiveInfinity));
        Assert.IsTrue(FullFloat.IsFinite(one));
        Assert.IsTrue(FullFloat.IsFinite(zero));
    }

    [TestMethod]
    public void BadArguments()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => FullFloat.Add(FullFloat.One, FullFloat.One, 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => FullFloat.One.WithPrecision(-5));
        Assert.ThrowsException<OverflowException>(() => FullFloat.One.WithPrecision(int.MaxValue));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => FullFloat.Add(FullFloat.One, FullFloat.One, (RoundingMode)7));
        Assert.ThrowsException<ArgumentNullException>(() => { FullFloat x = (FullInt)null!; });
    }

    // ---- the precision rule (rule N) ----

    [TestMethod]
    public void TheLargerPrecisionWins()
    {
        FullFloat a = At(3, 53), b = At(5, 1000), c = At(7, 24);
        Assert.AreEqual(1000, (a + b).Precision);
        Assert.AreEqual(1000, (b - a).Precision);
        Assert.AreEqual(1000, (a * b).Precision);
        Assert.AreEqual(1000, (b / a).Precision);
        Assert.AreEqual(53, (a + c).Precision);
        Assert.AreEqual(1000, FullFloat.FusedMultiplyAdd(a, c, b).Precision);
        Assert.AreEqual(1000, FullFloat.FusedMultiplyAdd(b, c, a).Precision);
        Assert.AreEqual(53, FullFloat.FusedMultiplyAdd(a, c, c).Precision);
        Assert.AreEqual(24, FullFloat.Sqrt(c).Precision);
        Assert.AreEqual(24, (-c).Precision);
        Assert.AreEqual(24, FullFloat.Abs(c).Precision);
        Assert.AreEqual(1000, FullFloat.Add(a, b, RoundingMode.Floor).Precision);
        Assert.AreEqual(77, FullFloat.Add(a, b, 77).Precision);
        Assert.AreEqual(77, FullFloat.Sqrt(b, 77, RoundingMode.Up).Precision);
        // a computed zero, infinity or NaN follows the same rows
        Assert.AreEqual(1000, (b - b).Precision);
        Assert.AreEqual(1000, (b / FullFloat.Zero.WithPrecision(2)).Precision);
        Assert.AreEqual(1000, (FullFloat.NaN.WithPrecision(1000) + a).Precision);
    }

    [TestMethod]
    public void WhatNobodySizedHasTheDefault()
    {
        Assert.AreEqual(D, ((FullFloat)3).Precision);
        Assert.AreEqual(D, ((FullFloat)long.MinValue).Precision);
        Assert.AreEqual(D, ((FullFloat)ulong.MaxValue).Precision);
        Assert.AreEqual(D, ((FullFloat)0.1).Precision);
        Assert.AreEqual(D, ((FullFloat)0.1f).Precision);
        Assert.AreEqual(D, FullFloat.One.Precision);
        Assert.AreEqual(D, FullFloat.NaN.Precision);
        Assert.AreEqual(D, FullFloat.NegativeInfinity.Precision);
        Assert.AreEqual(D, ((FullFloat)new FullInt(12345)).Precision);
        // the creep below D (the price of the rule, stated in the design): a sized value meets an unsized one
        Assert.AreEqual(D, (At(3, 53) * FullFloat.One).Precision);
        Assert.AreEqual(D, (At(3, 53) + (FullFloat)1).Precision);
    }

    [TestMethod]
    public void AnIntegerOperandDoesNotBringAPrecision()
    {
        FullFloat x = At(5, 24);
        Assert.AreEqual(24, (x * 3).Precision);
        Assert.AreEqual(24, (3 * x).Precision);
        Assert.AreEqual(24, (x + 1).Precision);
        Assert.AreEqual(24, (1 - x).Precision);
        Assert.AreEqual(24, (x / 3).Precision);
        Assert.AreEqual(24, (1 / x).Precision);
        Assert.AreEqual(24, (x * ulong.MaxValue).Precision);
        Assert.AreEqual(24, (x * new FullInt(3)).Precision);
        Assert.AreEqual(D, (x * (FullFloat)3).Precision);      // the conversion does (on purpose)
        // one rounding, at x's precision: 5 · (2^24 + 1) needs 27 bits
        Assert.AreEqual(Show(FullFloat.Multiply(x, (FullFloat)((1L << 24) + 1), 24)), Show(x * ((1L << 24) + 1)));
        Assert.AreEqual("0x1.555556p-2", (At(1, 24) / 3).ToString());
    }

    [TestMethod]
    public void ALongIntegerKeepsEveryBit()
    {
        FullInt big = (FullInt.One << 199) + 1;                 // 200 bits
        FullFloat f = big;
        Assert.AreEqual(200, f.Precision);
        var (m, e) = f.ToParts();
        Assert.AreEqual(big, m);
        Assert.AreEqual(0L, e);
        // the larger wins: nothing is lost at 200 bits
        Assert.AreEqual(200, (f + 1).Precision);
        Assert.AreEqual(big + 1, (f + 1).ToParts().Magnitude << (int)(f + 1).ToParts().Exponent);
        Assert.AreEqual(200, (f + FullFloat.One).Precision);
        // the integer overload rounds to the FullFloat operand's precision; the conversion keeps every bit
        FullFloat x = FullFloat.One;
        Assert.AreEqual(D, (x + big).Precision);
        Assert.AreEqual(200, (x + (FullFloat)big).Precision);
        Assert.AreEqual("0x1p+199", (x + big).ToString());      // 2^199 + 2 rounded to 128 bits
        // the bit length counts trailing zeros: one word of mantissa, 5001 bits of precision
        FullFloat p = FullInt.One << 5000;
        Assert.AreEqual(5001, p.Precision);
        Assert.AreEqual("0x1p+5000", p.ToString());
        Assert.AreEqual(D, ((FullFloat)(FullInt.One << 127)).Precision);
        Assert.AreEqual(129, ((FullFloat)(FullInt.One << 128)).Precision);
        Assert.AreEqual("-0x1p+128", ((FullFloat)(-(FullInt.One << 128))).ToString());
        Assert.AreEqual(129, ((FullFloat)(-(FullInt.One << 128))).Precision);
    }

    [TestMethod]
    public void WithPrecisionRoundsOnlyWhenItMust()
    {
        FullFloat x = (FullFloat)0x1FFFF;                       // 17 bits
        Assert.AreEqual(Show(x), Show(x.WithPrecision(17)));
        Assert.AreEqual(Show(x), Show(x.WithPrecision(5000)));
        Assert.AreEqual("0x1p+17", x.WithPrecision(16).ToString());
        Assert.AreEqual("0x1.fffep+16", x.WithPrecision(16, RoundingMode.Down).ToString());
        Assert.AreEqual(16, x.WithPrecision(16).Precision);
        Assert.AreEqual(Show(x), Show(x.WithPrecision(x.Precision)));
        Assert.AreEqual("-0", FullFloat.NegativeZero.WithPrecision(3).ToString());
    }

    [TestMethod]
    public void BitsForDigits()
    {
        Assert.AreEqual(4, FullFloat.BitsForDigits(1));
        Assert.AreEqual(64, FullFloat.BitsForDigits(19));
        Assert.AreEqual(127, FullFloat.BitsForDigits(38));
        Assert.AreEqual(167, FullFloat.BitsForDigits(50));
        Assert.AreEqual(3322, FullFloat.BitsForDigits(1000));
        Assert.AreEqual(332192810, FullFloat.BitsForDigits(100000000));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => FullFloat.BitsForDigits(0));
        Assert.ThrowsException<OverflowException>(() => FullFloat.BitsForDigits(int.MaxValue));
    }

    // ---- integers ----

    [TestMethod]
    public void IntegersAreExact()
    {
        long[] values = { 0, 1, -1, 2, 3, 255, -256, int.MaxValue, int.MinValue, long.MaxValue, long.MinValue, 1L << 62, -(1L << 53) - 1 };
        foreach (long v in values)
        {
            FullFloat x = v;
            if (v == 0) { Assert.IsTrue(x.IsZero); continue; }
            var (m, e) = x.ToParts();
            Assert.AreEqual(new FullInt(v), x.IsNegative ? -(m << (int)e) : m << (int)e, v.ToString());
            Assert.IsTrue(x == (FullFloat)new FullInt(v));
            Assert.AreEqual(x.GetHashCode(), ((FullFloat)new FullInt(v)).GetHashCode());
        }
        FullFloat u = ulong.MaxValue;
        Assert.AreEqual("0x1.fffffffffffffffep+63", u.ToString());
        Assert.AreEqual("0x1.8p+1", ((FullFloat)(byte)3).ToString());
        Assert.AreEqual("-0x1.8p+1", ((FullFloat)(sbyte)-3).ToString());
        Assert.AreEqual("-0x1p+63", ((FullFloat)long.MinValue).ToString());
#if NET8_0_OR_GREATER
        Assert.AreEqual("0x1.fffffffffffffffffffffffffffffffep+127", ((FullFloat)UInt128.MaxValue).ToString());
        Assert.AreEqual("-0x1p+127", ((FullFloat)Int128.MinValue).ToString());
        Assert.AreEqual("0x1.fffffffffffffffffffffffffffffffcp+126", ((FullFloat)Int128.MaxValue).ToString());
        Assert.AreEqual(D, ((FullFloat)UInt128.MaxValue).Precision);
        Assert.IsTrue((FullFloat)(Int128)(-5) == (FullFloat)(-5));
#endif
    }

    // the operator matrix (design §5): every pairing must compile without a cast and without ambiguity
    [TestMethod]
    public void OperatorMatrixCompiles()
    {
        FullFloat x = At(6, 24);
        sbyte i8 = 2; byte u8 = 2; short i16 = 2; ushort u16 = 2; int i32 = 2; uint u32 = 2; long i64 = 2; ulong u64 = 2;
        nint ni = 2; nuint nu = 2; char ch = (char)2;
        var fi = new FullInt(2);
        FullFloat[] results =
        {
            x + i8, x - i8, x * i8, x / i8, i8 + x, i8 - x, i8 * x, i8 / x,
            x + u8, x - u8, x * u8, x / u8, u8 + x, u8 - x, u8 * x, u8 / x,
            x + i16, x - i16, x * i16, x / i16, i16 + x, i16 - x, i16 * x, i16 / x,
            x + u16, x - u16, x * u16, x / u16, u16 + x, u16 - x, u16 * x, u16 / x,
            x + i32, x - i32, x * i32, x / i32, i32 + x, i32 - x, i32 * x, i32 / x,
            x + u32, x - u32, x * u32, x / u32, u32 + x, u32 - x, u32 * x, u32 / x,
            x + i64, x - i64, x * i64, x / i64, i64 + x, i64 - x, i64 * x, i64 / x,
            x + u64, x - u64, x * u64, x / u64, u64 + x, u64 - x, u64 * x, u64 / x,
            x + ni, x - ni, x * ni, x / ni, ni + x, ni - x, ni * x, ni / x,
            x + nu, x - nu, x * nu, x / nu, nu + x, nu - x, nu * x, nu / x,
            x + ch, x - ch, x * ch, x / ch, ch + x, ch - x, ch * x, ch / x,
            x + fi, x - fi, x * fi, x / fi, fi + x, fi - x, fi * x, fi / x,
            x + 2, x - 2, x * 2, x / 2, 2 + x, 2 - x, 2 * x, 2 / x,
            x + 2u, x * 2L, x * 2UL, 2UL * x,
        };
        foreach (FullFloat r in results) Assert.AreEqual(24, r.Precision);
        string[] expected = { "0x1p+3", "0x1p+2", "0x1.8p+3", "0x1.8p+1", "0x1p+3", "-0x1p+2", "0x1.8p+3", "0x1.555556p-2" };
        for (int i = 0; i < 13 * 8; i++) Assert.AreEqual(expected[i % 8], results[i].ToString(), "entry " + i);

        bool all = x == 6 && 6 == x && x != 7 && x < 7 && x <= 6 && x > 5 && x >= 6 && 5 < x && x > u64 && x >= i8
            && x == new FullInt(6) && x < 7u && x > 5L && !(x < i16);
        Assert.IsTrue(all);
#if NET8_0_OR_GREATER
        Assert.IsTrue(x == (Int128)6 && x < (UInt128)7);
#endif
    }

    // ---- order, equality, the hash: by value ----

    [TestMethod]
    public void EqualValuesInDifferentFormsCompareAndHashAlike()
    {
        FullFloat a = (FullFloat)3;
        FullFloat b = At(3, 1000);
        FullFloat c = (FullFloat)new FullInt(3);
        FullFloat d = FullFloat.FromParts(false, new FullInt(3) << 300, -300, 400);
        FullFloat f = (FullFloat)3.0;
        foreach (FullFloat y in new[] { b, c, d, f })
        {
            Assert.IsTrue(a == y);
            Assert.IsTrue(a.Equals(y));
            Assert.AreEqual(0, a.CompareTo(y));
            Assert.AreEqual(a.GetHashCode(), y.GetHashCode());
        }
        Assert.AreNotEqual(a.GetHashCode(), (-a).GetHashCode());
        Assert.AreNotEqual(a.GetHashCode(), ((FullFloat)6).GetHashCode());
        // a long mantissa against its rounded neighbour
        FullFloat third = FullFloat.Divide(FullFloat.One, (FullFloat)3, 1000);
        FullFloat third128 = third.WithPrecision(128);
        Assert.IsTrue(third != third128);
        Assert.IsTrue(third128 > third);                        // 0.0101…01|01… rounds up at an even bit count
        Assert.IsTrue(-third128 < -third);
        Assert.AreEqual(third.GetHashCode(), FullFloat.Divide(FullFloat.One, (FullFloat)3, 1000).GetHashCode());
    }

    [TestMethod]
    public void OrderAgreesWithDouble()
    {
        double[] values =
        {
            double.NaN, double.NegativeInfinity, -double.MaxValue, -1e300, -3.5, -1, -0.1, -double.Epsilon, -0.0, 0.0,
            double.Epsilon, 2.2250738585072014e-308, 0.1, 0.5, 1, 1.0000000000000002, 2, 3.5, 1e300, double.MaxValue, double.PositiveInfinity,
        };
        foreach (double p in values)
            foreach (double q in values)
            {
                FullFloat x = (FullFloat)p, y = (FullFloat)q;
                string what = p.ToString("R", CultureInfo.InvariantCulture) + " ? " + q.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(p == q, x == y, what);
                Assert.AreEqual(p != q, x != y, what);
                Assert.AreEqual(p < q, x < y, what);
                Assert.AreEqual(p <= q, x <= y, what);
                Assert.AreEqual(p > q, x > y, what);
                Assert.AreEqual(p >= q, x >= y, what);
                Assert.AreEqual(p.CompareTo(q), x.CompareTo(y), what);
                Assert.AreEqual(p.Equals(q), x.Equals(y), what);
                if (p.Equals(q)) Assert.AreEqual(x.GetHashCode(), y.GetHashCode(), what);
            }
    }

    // ---- double as a reference ----

    private static double RandomDouble(Random rng)
    {
        switch (rng.Next(12))
        {
            case 0: return BitConverter.Int64BitsToDouble((long)rng.Next(1, 1 << 20) | ((long)rng.Next(2) << 63));          // small subnormals
            case 1: return BitConverter.Int64BitsToDouble(((long)rng.Next(0, 3) << 52) | NextBits52(rng));                  // around the smallest normal
            case 2: return BitConverter.Int64BitsToDouble(((long)rng.Next(0x7FC, 0x7FF) << 52) | NextBits52(rng));          // large
            case 3: return rng.Next(-20, 21);
            case 4: return Math.Pow(2, rng.Next(-1074, 1024)) * (rng.Next(2) == 0 ? 1 : -1);
            case 5:
            case 6: return BitConverter.Int64BitsToDouble(((long)rng.Next(1023 - 60, 1023 + 60) << 52) | NextBits52(rng) | ((long)rng.Next(2) << 63));
            default:
                long raw = ((long)rng.Next() << 33) ^ ((long)rng.Next() << 11) ^ rng.Next();
                double d = BitConverter.Int64BitsToDouble(raw);
                return double.IsNaN(d) ? 1.5 : d;
        }
    }

    private static long NextBits52(Random rng) => (((long)rng.Next() << 21) ^ rng.Next()) & ((1L << 52) - 1);

    // .NET Framework in a 32-bit process computes doubles on the x87 unit: a subnormal result of
    // * or / is rounded twice there (to 53 bits, then to the subnormal's fewer bits), so the machine
    // is not a reference for those; everywhere else it is
    private static readonly bool X87 = IntPtr.Size == 4 &&
        System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription.StartsWith(".NET Framework", StringComparison.Ordinal);

    private static void SameDouble(double expected, double got, string what)
    {
        if (double.IsNaN(expected)) { Assert.IsTrue(double.IsNaN(got), what); return; }
        if (X87 && (what[0] == '*' || what[0] == '/') && Math.Abs(expected) < 2.2250738585072014E-308 && expected != 0) return;
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(got),
            what + ": expected " + expected.ToString("R", CultureInfo.InvariantCulture) + ", got " + got.ToString("R", CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void DoubleRoundTripsExactly()
    {
        double[] fixedValues =
        {
            0.0, -0.0, 1, -1, 0.1, double.Epsilon, -double.Epsilon, double.MaxValue, double.MinValue, 2.2250738585072014e-308,
            2.2250738585072009e-308, double.PositiveInfinity, double.NegativeInfinity, double.NaN, 4.9406564584124654e-324 * 3,
        };
        var rng = new Random(20261229);
        for (int i = 0; i < 20000; i++)
        {
            double d = i < fixedValues.Length ? fixedValues[i] : RandomDouble(rng);
            FullFloat x = (FullFloat)d;
            SameDouble(d, (double)x, "round trip");
            Assert.AreEqual(D, x.Precision);
            // to float: one rounding, as the cast of the double
            float f = (float)d;
            float g = (float)x;
            if (float.IsNaN(f)) Assert.IsTrue(float.IsNaN(g));
            else Assert.AreEqual(BitConverter.ToInt32(BitConverter.GetBytes(f), 0), BitConverter.ToInt32(BitConverter.GetBytes(g), 0), d.ToString("R", CultureInfo.InvariantCulture));
            SameDouble(f, (double)(FullFloat)f, "float in");
        }
        Assert.AreEqual("0x1.999999999999ap-4", ((FullFloat)0.1).ToString());
        Assert.AreEqual("0x1p-1074", ((FullFloat)double.Epsilon).ToString());
        Assert.AreEqual("0x1.fffffffffffffp+1023", ((FullFloat)double.MaxValue).ToString());
    }

    [TestMethod]
    public void ToDoubleRoundsOnce()
    {
        // halfway between two doubles, and a hair to either side: 1 + 2^-53 (+/- 2^-200)
        FullFloat one = FullFloat.One.WithPrecision(300);
        FullFloat half = FullFloat.FromParts(false, FullInt.One, -53, 300);
        FullFloat hair = FullFloat.FromParts(false, FullInt.One, -200, 300);
        SameDouble(1.0, (double)(one + half), "tie to even");
        SameDouble(1.0000000000000002, (double)(one + half + hair), "above the tie");
        SameDouble(1.0, (double)(one + half - hair), "below the tie");
        SameDouble(1.0000000000000004, (double)(one + 3 * half), "tie to even, upward");
        // the subnormal range: the tie at half the smallest subnormal goes to zero, above it to the smallest
        FullFloat tiny = FullFloat.FromParts(false, FullInt.One, -1075, 300);
        SameDouble(0.0, (double)tiny, "half the smallest subnormal");
        SameDouble(double.Epsilon, (double)(tiny + FullFloat.FromParts(false, FullInt.One, -1300, 300)), "above half the smallest subnormal");
        SameDouble(-0.0, (double)(-tiny), "the sign of an underflow");
        SameDouble(double.Epsilon * 2, (double)(3 * tiny), "a tie between subnormals goes to even");
        SameDouble(double.Epsilon * 2, (double)(5 * tiny), "a tie between subnormals goes to even");
        // the top: the largest double plus half an ulp is a tie that goes to infinity
        FullFloat max = ((FullFloat)double.MaxValue).WithPrecision(300);
        FullFloat halfUlp = FullFloat.FromParts(false, FullInt.One, 970, 300);
        SameDouble(double.PositiveInfinity, (double)(max + halfUlp), "overflow at the tie");
        SameDouble(double.MaxValue, (double)(max + halfUlp - FullFloat.FromParts(false, FullInt.One, 800, 300)), "just below the tie");
        SameDouble(double.NegativeInfinity, (double)(-(max + halfUlp)), "negative overflow");
        // float
        Assert.AreEqual(float.PositiveInfinity, (float)(FullFloat)1e39);
        Assert.AreEqual(0f, (float)(FullFloat)1e-46);
        Assert.AreEqual(float.Epsilon, (float)(FullFloat)1e-45);
        Assert.AreEqual(1.0f, (float)(one + FullFloat.FromParts(false, FullInt.One, -24, 300)));
    }

    // (double)(x op y) on converted doubles is the IEEE result: 128 bits are more than 2 · 53 + 2,
    // (the fused multiply-add is computed exactly, at 4400 bits: its result may be subnormal)
    // so the second rounding is innocuous (design §4, "a reference for double")
    [TestMethod]
    public void OneOperationOnDoublesGivesTheIeeeResult()
    {
        var rng = new Random(20261230);
        for (int i = 0; i < 30000; i++)
        {
            double p = RandomDouble(rng), q = RandomDouble(rng);
            if (rng.Next(8) == 0) q = p * (1 + (rng.Next(-4, 5)) * 2.220446049250313e-16);     // near cancellation
            FullFloat x = (FullFloat)p, y = (FullFloat)q;
            string what = p.ToString("R", CultureInfo.InvariantCulture) + ", " + q.ToString("R", CultureInfo.InvariantCulture);
            SameDouble(p + q, (double)(x + y), "+ " + what);
            SameDouble(p - q, (double)(x - y), "- " + what);
            SameDouble(p * q, (double)(x * y), "* " + what);
            SameDouble(p / q, (double)(x / y), "/ " + what);
            SameDouble(Math.Sqrt(p), (double)FullFloat.Sqrt(x), "sqrt " + what);
#if NET8_0_OR_GREATER
            double r = RandomDouble(rng);
            SameDouble(Math.FusedMultiplyAdd(p, q, r), (double)FullFloat.FusedMultiplyAdd(x, y, (FullFloat)r, 4400), "fma " + what);
#endif
        }
    }

    // ---- the exponent range ----

    [TestMethod]
    public void BeyondTheRange()
    {
        FullFloat big = FullFloat.FromParts(false, FullInt.One, FullFloat.MaxExponent, 64);
        FullFloat small = FullFloat.FromParts(false, FullInt.One, FullFloat.MinExponent, 64);
        Assert.IsTrue(FullFloat.IsPositiveInfinity(big * 2));
        Assert.IsTrue(FullFloat.IsNegativeInfinity(-big * 2));
        Assert.IsTrue(FullFloat.IsPositiveInfinity(big + big));
        // toward zero: the largest number of the precision
        Assert.AreEqual("0x1.fffffffffffffffep+1073741822", FullFloat.Multiply(big, (FullFloat)2, 64, RoundingMode.Down).ToString());
        Assert.AreEqual("0x1.cp+1073741822", FullFloat.Multiply(big, (FullFloat)2, 3, RoundingMode.Floor).ToString());
        Assert.IsTrue(FullFloat.IsNegativeInfinity(FullFloat.Multiply(-big, (FullFloat)2, 3, RoundingMode.Floor)));
        // below the smallest number: zero keeps the sign; no subnormals
        Assert.AreEqual("0", (small / 2).ToString());                           // exactly half: the tie goes to zero
        Assert.AreEqual("-0", (-small / 2).ToString());
        Assert.AreEqual("0x1p-1073741824", (small * 3 / 4).ToString());
        Assert.AreEqual("0x1p-1073741824", FullFloat.Divide(small, (FullFloat)1000, 64, RoundingMode.Up).ToString());
        Assert.AreEqual("0x1p-1073741824", FullFloat.Divide(small, (FullFloat)2, 64, RoundingMode.HalfUp).ToString());
        Assert.AreEqual("0", FullFloat.Divide(small, (FullFloat)2, 64, RoundingMode.HalfDown).ToString());
        // a far operand only decides the direction
        Assert.AreEqual("0x1p+1073741822", (big + small).ToString());
        Assert.AreEqual("0x1.0000000000000002p+1073741822", FullFloat.Add(big, small, RoundingMode.Up).ToString());
        Assert.AreEqual("0x1.fffffffffffffffep+1073741821", FullFloat.Subtract(big, small, RoundingMode.Down).ToString());
        Assert.AreEqual("0x1p+536870911", FullFloat.Sqrt(big).ToString());
    }

    [TestMethod]
    public void TextIsTheExactHexadecimalForm()
    {
        Assert.AreEqual("0x1p+0", FullFloat.One.ToString());
        Assert.AreEqual("-0x1p+0", FullFloat.NegativeOne.ToString());
        Assert.AreEqual("0x1.8p+1", ((FullFloat)3).ToString());
        Assert.AreEqual("NaN", FullFloat.NaN.ToString());
        Assert.AreEqual("Infinity", FullFloat.PositiveInfinity.ToString());
        Assert.AreEqual("-Infinity", FullFloat.NegativeInfinity.ToString());
        Assert.AreEqual("0x1.55555555555555555555555555555556p-2", (FullFloat.One / 3).ToString());
    }
}
