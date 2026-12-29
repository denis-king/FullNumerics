using System.Diagnostics;
using System.Globalization;

namespace FullNumerics.DecimalTests;

/// <summary>
/// The scenarios of the audit of 2026-12-23 (design §29.2): exact cases that hung Ziv's loop and
/// arguments at the scale limits that built huge powers of ten. Each answers fast or throws
/// OverflowException before allocating; every case runs under its own time limit.
/// </summary>
[TestClass]
public class AuditScenarioTests
{
    private const int Limit = 20_000;

    private static FullDecimal D(string s) => FullDecimal.Parse(s, CultureInfo.InvariantCulture);

    private static string S(FullDecimal x) => x.ToString(CultureInfo.InvariantCulture);

    // a case that must finish within a few seconds even on a loaded machine
    private static T Fast<T>(Func<T> f, int ms = 5000)
    {
        var sw = Stopwatch.StartNew();
        T r = f();
        Assert.IsTrue(sw.ElapsedMilliseconds < ms, $"took {sw.ElapsedMilliseconds} ms");
        return r;
    }

    private static void FastOverflow(Func<object> f, int ms = 5000)
    {
        var sw = Stopwatch.StartNew();
        Assert.ThrowsException<OverflowException>(() => f());
        Assert.IsTrue(sw.ElapsedMilliseconds < ms, $"took {sw.ElapsedMilliseconds} ms");
    }

    [TestMethod, Timeout(Limit)]
    public void B1_PowOfOne()
    {
        Assert.AreEqual("1", S(Fast(() => FullDecimal.Pow(1, FullDecimal.One / 3))));
        Assert.AreEqual("1", S(Fast(() => FullDecimal.Pow(1, D("0.333333333333333333")))));
        Assert.AreEqual("1", S(Fast(() => FullDecimal.Pow(1, FullDecimal.One / 3, 30, RoundingMode.Floor))));
        Assert.AreEqual("1.0", S(Fast(() => FullDecimal.Pow(D("1.00"), D("0.5")))));
        Assert.AreEqual("1", S(Fast(() => FullDecimal.Pow(1, D("1E+1000000000")))));
        Assert.AreEqual("-1", S(Fast(() => FullDecimal.Pow(-1, D("12345678901234567891")))));
        Assert.AreEqual("1", S(Fast(() => FullDecimal.Pow(-1, D("1E+1000000000")))));
    }

    [TestMethod, Timeout(Limit)]
    public void B2_Atan2FarApart()
    {
        string halfPi = "1.570796326794896619";
        Assert.AreEqual(halfPi, S(Fast(() => FullDecimal.Atan2(D("1E+1000000000"), 1))));
        Assert.AreEqual("-" + halfPi, S(Fast(() => FullDecimal.Atan2(D("-1E+1000000000"), D("-1")))));
        Assert.AreEqual("1.000000000000000000E-30000000", S(Fast(() => FullDecimal.Atan2(D("1E-30000000"), 1))));
        Assert.AreEqual("9.999999999999999999E-30000001", S(Fast(() => FullDecimal.Atan2(D("1E-30000000"), 1, 19, RoundingMode.Down))));
        Assert.AreEqual("-1.000000000000000000E-1000000", S(Fast(() => FullDecimal.Atan2(-1, D("1E+1000000")))));
        Assert.AreEqual("3.141592653589793238", S(Fast(() => FullDecimal.Atan2(1, D("-1E+1000000")))));
        Assert.AreEqual("-3.141592653589793238", S(Fast(() => FullDecimal.Atan2(D("-1E-1073741760"), D("-1E+1073741760")))));
        // the same angle by Atan, both far ends
        Assert.AreEqual(halfPi, S(Fast(() => FullDecimal.Atan(D("1E+1000000000")))));
        Assert.AreEqual("1.000000000000000000E-30000000", S(Fast(() => FullDecimal.Atan(D("1E-30000000")))));
        // a moderate gap still agrees with the plain ratio
        Assert.AreEqual(S(FullDecimal.Atan(D("1E-40"))), S(FullDecimal.Atan2(D("1E-30"), D("1E+10"))));
        Assert.AreEqual(S(FullDecimal.Atan(D("3E+40"))), S(FullDecimal.Atan2(D("3E+30"), D("1E-10"))));
    }

    [TestMethod, Timeout(Limit)]
    public void I1_PowExactPowerOfTen()
    {
        Assert.AreEqual("1.000000000000000000E+1000001", S(Fast(() => FullDecimal.Pow(100, D("500000.5"), 19))));
        Assert.AreEqual("1.000000000000000000E+1000001", S(Fast(() => FullDecimal.Pow(100, D("500000.5")))));   // zeros toward the ideal scale 0, as the roots
        Assert.AreEqual("1E-1000001", S(Fast(() => FullDecimal.Pow(100, D("-500000.5")))));
        Assert.AreEqual("1E+500000", S(Fast(() => FullDecimal.Pow(D("1E+1000000"), D("0.5")))));
    }

    [TestMethod, Timeout(Limit)]
    public void I2_ExactLogOfPowersOfTen()
    {
        Assert.AreEqual("200000", S(Fast(() => FullDecimal.Log(D("1E+400000"), 100))));
        Assert.AreEqual("-200000", S(Fast(() => FullDecimal.Log(D("1E-400000"), 100))));
        Assert.AreEqual("0.5", S(Fast(() => FullDecimal.Log(10, D("1E+2")))));
        Assert.AreEqual("500000000", S(Fast(() => FullDecimal.Log(D("1E+1000000000"), 100))));
    }

    [TestMethod, Timeout(Limit)]
    public void I3_PowResources()
    {
        FastOverflow(() => FullDecimal.Pow(10000, D("1600000000000000000.5")));
        FastOverflow(() => FullDecimal.Pow(2, D("1E+1000000"), 5));
        FastOverflow(() => FullDecimal.Pow(2, D("1E+700000000"), 5));
        FastOverflow(() => FullDecimal.Pow(D("0.5"), D("-1E+700000000"), 5));
        Assert.AreEqual(S(FullDecimal.Exp(D("1E-100000"))), S(Fast(() => FullDecimal.Pow(2, D("1E-100000")))));
        Assert.AreEqual("0.9999999999999999999", S(Fast(() => FullDecimal.Pow(2, D("-1E-100000"), 19, RoundingMode.Down))));
        Assert.AreEqual("1.000000000000000001", S(Fast(() => FullDecimal.Pow(D("0.5"), D("-1E-100000"), 19, RoundingMode.Up))));
    }

    [TestMethod, Timeout(Limit)]
    public void I4_TrigonometryAtTheLimits()
    {
        Assert.AreEqual("1.2E-1073741758", S(Fast(() => FullDecimal.Sin(D("123E-1073741760"), 2))));
        Assert.AreEqual("1.3E-1073741758", S(Fast(() => FullDecimal.Tan(D("123E-1073741760"), 2, RoundingMode.Up))));
        Assert.AreEqual("1.23E-1073741758", S(Fast(() => FullDecimal.Sinh(D("123E-1073741760"), 3))));
        FastOverflow(() => FullDecimal.Sin(D("1E+650000000")));
        FastOverflow(() => FullDecimal.Cos(D("1E+1000000000")));
    }

    [TestMethod, Timeout(Limit)]
    public void I7_ConversionsDecideTheRangeFirst()
    {
        FastOverflow(() => (int)D("1E+10000000"));
        FastOverflow(() => (long)D("-1E+100000000"));
        FastOverflow(() => (ulong)D("1E+1000000000"));
        Assert.AreEqual(5, (int)D("5.9"));
#if NET8_0_OR_GREATER
        Assert.AreEqual(int.MaxValue, Fast(() => int.CreateSaturating(D("1E+1000000000"))));
        Assert.AreEqual(int.MinValue, Fast(() => int.CreateSaturating(D("-1E+1000000000"))));
        Assert.AreEqual(0, Fast(() => int.CreateTruncating(D("1E+1000000000"))));
        Assert.AreEqual(UInt128.MaxValue, Fast(() => UInt128.CreateSaturating(D("1E+40"))));
        // below 2^128 · something the truncation keeps the low bits of the integer
        Assert.AreEqual(unchecked((int)(ulong)(System.Numerics.BigInteger.Pow(10, 50) % (System.Numerics.BigInteger.One << 64))),
            int.CreateTruncating(D("1E+50")));
        Assert.ThrowsException<OverflowException>(() => int.CreateChecked(D("1E+1000000000")));
#endif
    }

    [TestMethod, Timeout(Limit)]
    public void I12_StripZerosOfLongPowers()
    {
        FullDecimal big = D("1E+1000000");
        Assert.AreEqual("1E+1000000", S(Fast(() => big / 1)));
        Assert.AreEqual(big, Fast(() => big / D("1.0")));
        FullDecimal q = Fast(() => D("12300000000000000000000000000000000000000E+999960") / 3);
        Assert.AreEqual("4.100000000000000000000000000000000000000E+999999", S(q));   // the ideal scale kept
    }

    [TestMethod, Timeout(Limit)]
    public void M2_RoundedAddWithAFarZero()
    {
        Assert.AreEqual("1.000000000E+600000000", S(Fast(() => FullDecimal.Add(D("1E+600000000"), D("0E-600000000"), 10))));
        Assert.AreEqual("1.235E+600000000", S(Fast(() => FullDecimal.Add(D("0E-600000000"), D("1.2345E+600000000"), 4, RoundingMode.Ceiling))));
        Assert.AreEqual("1.50", S(FullDecimal.Add(D("1.5"), D("0.00"), 10)));
    }

    [TestMethod, Timeout(Limit)]
    public void M8_RootOfLargeDegree()
    {
        FullDecimal r = Fast(() => FullDecimal.RootN(2, 50_000_000));
        Assert.AreEqual(S(FullDecimal.Pow(2, D("0.00000002"))), S(r));
        Assert.AreEqual(S(FullDecimal.Pow(2, D("0.00000002"), 30, RoundingMode.Floor)), S(Fast(() => FullDecimal.RootN(2, 50_000_000, 30, RoundingMode.Floor))));
        // an odd degree of a negative value: the mode applies to the signed result
        Assert.AreEqual("-" + S(FullDecimal.Pow(3, D("1") / 50_000_001, 25, RoundingMode.Down)),
            S(Fast(() => FullDecimal.RootN(-3, 50_000_001, 25, RoundingMode.Ceiling))));
        // exact roots of a large degree stay exact
        Assert.AreEqual("2", S(Fast(() => FullDecimal.RootN(FullDecimal.Pow(2, 100_000), 100_000))));
        Assert.AreEqual("2", S(Fast(() => FullDecimal.RootN(FullDecimal.Pow(2, 100_000), 100_000, 5))));   // the ideal scale 0
        // Acosh of a huge argument: ln(2x) without building x − 1 (4.6 s and 628 MB before)
        Assert.AreEqual("230258509.9925517490", S(Fast(() => FullDecimal.Acosh(D("1E+100000000")), 1000)));
        Assert.AreEqual(S(FullDecimal.Log(D("2E+100000000"), 30, RoundingMode.HalfEven)), S(Fast(() => FullDecimal.Acosh(D("1E+100000000"), 30, RoundingMode.HalfEven), 1000)));
    }

    [TestMethod]
    public void StepB_Parity()
    {
        // I10: the default division with a quotient of many integer digits, exact: unbuilt powers of ten
        Assert.AreEqual("1E+1000000000", S(Fast(() => D("1E+1000000000") / 1)));
        Assert.AreEqual("1.23456789012345678901234567890E+1000000000", S(Fast(() => D("1.23456789012345678901234567890E+1000000000") / 1)));
        Assert.AreEqual("6.1728394506172839450617283945E+999999999", S(Fast(() => D("1.23456789012345678901234567890E+1000000000") / 2)));
        FastOverflow(() => D("1E+1000000000") / 3);                 // inexact: a billion integer digits
        // M4: a null FullInt equals no FullDecimal
        FullInt? none = null;
        Assert.IsFalse(D("1.5") == none);
        Assert.IsTrue(D("1.5") != none);
        Assert.IsFalse(none == FullDecimal.Zero);
        Assert.IsTrue(D("3.0") == new FullInt(3));
        Assert.IsTrue(new FullInt(3) != D("3.5"));
#if NET8_0_OR_GREATER
        // M1: Half rounded once: 1 + 2^-11 + 2^-60 lies above the midpoint of 1 and 1 + 2^-10 (through
        // double it would round to that midpoint, then to even: 1)
        FullDecimal v = FullDecimal.FromDoubleExact(1 + Math.Pow(2, -11)) + FullDecimal.FromDoubleExact(Math.Pow(2, -60));
        Assert.AreEqual(BitConverter.UInt16BitsToHalf(0x3C01), (Half)v);
        Assert.AreEqual((Half)1, (Half)FullDecimal.FromDoubleExact(1 + Math.Pow(2, -11)));   // the midpoint: to even
        Assert.AreEqual(Half.PositiveInfinity, (Half)D("65520"));
        Assert.AreEqual(Half.MaxValue, (Half)D("65519.99"));
        Assert.AreEqual(Half.Epsilon, (Half)D("5.97E-8"));
        Assert.AreEqual((Half)0, (Half)D("2.98E-8"));
        Assert.AreEqual(-Half.Epsilon, (Half)D("-2.99E-8"));
        var rnd = new Random(1223);
        for (int i = 0; i < 20000; i++)
        {
            double d = (rnd.NextDouble() - 0.5) * Math.Pow(2, rnd.Next(-30, 18));
            Assert.AreEqual((Half)d, (Half)FullDecimal.FromDoubleExact(d), $"{d:R}");   // .NET rounds double to Half once
        }
        FastOverflow(() => (object)(Int128)D("1E+1000000000"));
#endif
    }

    [TestMethod]
    public void StepC_Api()
    {
        Assert.AreEqual(19, FullDecimal.DefaultDigits);
        Assert.AreEqual((1 << 30) - 64, FullDecimal.MaxScale);
        var e = Assert.ThrowsException<OverflowException>(() => FullDecimal.Exp(1, 600_000_000));
        StringAssert.Contains(e.Message, "functions' limit of 500000000");
        Assert.ThrowsException<OverflowException>(() => FullDecimal.Sin(1, 500_000_001, RoundingMode.HalfEven));
    }

    [TestMethod]
    public void I6_ConstantsAreTheRoundedValues()
    {
#if NET8_0_OR_GREATER
        Assert.AreEqual(FullDecimal.E(19), GetE<FullDecimal>());
        Assert.AreEqual(FullDecimal.Pi(19), GetPi<FullDecimal>());
        Assert.AreEqual(FullDecimal.RoundToPrecision(FullDecimal.Pi(25) * 2, 19), GetTau<FullDecimal>());
#endif
    }

    // audit of 2026-12-29, K1: sin's error bound from the versine overflowed a long at 3045-4226 digits
    // (26-28 doublings), so Sin / Tan / Cos near π/2 lost a unit in the last digit on inputs close to a
    // rounding boundary. x just above asin(y) or atan(y): Down must give y, Up must not
    [TestMethod, Timeout(Limit)]
    public void K1_SinTanAt3045To4226Digits()
    {
        var ys = new[] { FullDecimal.Pi(19) / 1000, FullDecimal.E(19) / 1000, D("0.025") };
        foreach (int d in new[] { 3045, 3500, 4000, 4226 })
            foreach (var y in ys)
            {
                var xs = FullDecimal.Asin(y, d + 25, RoundingMode.Ceiling);
                var xt = FullDecimal.Atan(y, d + 25, RoundingMode.Ceiling);
                Assert.AreEqual(y, FullDecimal.Sin(xs, d, RoundingMode.Down), $"Sin Down {d} {S(y)}");
                Assert.AreNotEqual(y, FullDecimal.Sin(xs, d, RoundingMode.Up), $"Sin Up {d} {S(y)}");
                Assert.AreEqual(y, FullDecimal.Tan(xt, d, RoundingMode.Down), $"Tan Down {d} {S(y)}");
                Assert.AreNotEqual(y, FullDecimal.Tan(xt, d, RoundingMode.Up), $"Tan Up {d} {S(y)}");
            }
        // cos(π/2 − y) = sin y: the angle near π/2, its sine just above y once rounded up
        var pi = FullDecimal.Pi(4300);
        foreach (int d in new[] { 3500, 4000 })
        {
            var y = ys[0];
            var x = FullDecimal.Subtract(pi * D("0.5"), FullDecimal.Asin(y, d + 25, RoundingMode.Ceiling), d + 40, RoundingMode.Floor);
            Assert.AreEqual(y, FullDecimal.Cos(x, d, RoundingMode.Down), $"Cos Down {d}");
        }
    }

    // audit of 2026-12-29, K2: Ziv's precision limit counted only the digits asked for, so a long argument
    // whose function value is close to a short decimal threw OverflowException; now the arguments' digits count
    [TestMethod, Timeout(Limit)]
    public void K2_LongArgumentsNearShortResults()
    {
        var h = RoundingMode.HalfEven;
        Assert.AreEqual("-1.000000000000000000", S(Fast(() => FullDecimal.Cos(FullDecimal.Pi(3000)))));
        Assert.AreEqual("1.000000000000000000", S(Fast(() => FullDecimal.Sin(FullDecimal.Pi(3000) * D("0.5")))));
        Assert.AreEqual("1.000000000000000000E-1800", S(Fast(() => FullDecimal.Log(1 + D("1E-1800")))));
        Assert.AreEqual("9.999999999999999999E-1801", S(Fast(() => FullDecimal.Log(1 + D("1E-1800"), 19, RoundingMode.Down))));
        Assert.AreEqual("-1.000000000000000000E-1800", S(Fast(() => FullDecimal.Log(1 - D("1E-1800")))));
        Assert.AreEqual("2.000000000000000000", S(Fast(() => FullDecimal.Exp(FullDecimal.Log(2, 1800, h)))));
        Assert.AreEqual("1.000000000000000000", S(Fast(() => FullDecimal.Log(FullDecimal.Exp(1, 1800, h)))));
        Assert.AreEqual("0.5000000000000000000", S(Fast(() => FullDecimal.Sin(FullDecimal.Asin(D("0.5"), 1800, h)))));
        Assert.AreEqual("2.000000000000000000", S(Fast(() => FullDecimal.Tan(FullDecimal.Atan(2, 1800, h)))));
        Assert.AreEqual("3.000000000000000000", S(Fast(() => FullDecimal.Pow(2, FullDecimal.Log2(3, 1800, h)))));
        Assert.AreEqual("3.000000000000000000", S(Fast(() => FullDecimal.Log10(1000 + D("1E-2000")))));
        Assert.AreEqual("2.000000000000000000", S(Fast(() => FullDecimal.Log(9 + D("1E-2000"), 3))));
        Assert.AreEqual("2.000000000000000000E-2000", S(Fast(() => FullDecimal.Acosh(1 + D("2E-4000")))));
        Assert.AreEqual("2.000000000000000000E-2000", S(Fast(() => FullDecimal.Acos(1 - D("2E-4000")))));
        Assert.AreEqual("1.010000000000000000", S(Fast(() => FullDecimal.RootN(FullDecimal.Pow(D("1.01"), 2000, 2000), 2000))));
        Assert.AreEqual("100.9999999999999999", S(Fast(() => FullDecimal.RootN(FullDecimal.Pow(101, 2000) - 1, 2000, 19, RoundingMode.Floor))));
    }

    // audit of 2026-12-29, I13: the public StripTrailingZeros stripped 19 digits at a time (10^1000000: 31 s)
    [TestMethod, Timeout(Limit)]
    public void I13_StripTrailingZerosOfLongValues()
    {
        var p = D("1" + new string('0', 300000));
        var r = Fast(() => p.StripTrailingZeros());
        Assert.AreEqual("1E+300000", S(r));
        var q = D("12" + new string('0', 200000) + "0.000");
        Assert.AreEqual("1.2E+200002", S(Fast(() => q.StripTrailingZeros())));
        var x = (FullDecimal)FullInt.Pow(5, 100000) * D("1" + new string('0', 150000));
        var rx = Fast(() => x.StripTrailingZeros());
        Assert.AreEqual(-150000, rx.Scale);
        Assert.AreEqual(x, rx);
    }

    // audit of 2026-12-29, I14: Pow(±10^k, n, digits) built the exact power (Pow(1000, 24154000, 5): 4 s; a
    // mantissa 10^29: out of memory). Now built directly, in the form the ordinary path gives
    [TestMethod, Timeout(Limit)]
    public void I14_PowOfPowersOfTen()
    {
        Assert.AreEqual("1.0000E+72462000", S(Fast(() => FullDecimal.Pow(1000, 24154000, 5))));
        Assert.AreEqual("1.0000E+24154000", S(Fast(() => FullDecimal.Pow(D("10.0"), 24154000, 5))));
        Assert.AreEqual("1E-72462000", S(Fast(() => FullDecimal.Pow(1000, -24154000, 5))));
        Assert.AreEqual("-1.000E+9", S(FullDecimal.Pow(-1000, 3, 4)));
        Assert.AreEqual("1000000", S(FullDecimal.Pow(1000, 2, 19)));
        Assert.AreEqual("1000.000", S(FullDecimal.Pow(D("10.0"), 3, 19)));
        Assert.AreEqual("1.0E+3", S(FullDecimal.Pow(D("10.0"), 3, 2)));
        Assert.AreEqual("1E+4", S(FullDecimal.Pow(D("0.010"), -2, 5)));
        Assert.AreEqual("0.000001", S(FullDecimal.Pow(1000, -2, 3)));
    }

    // audit of 2026-12-29, I15: Acos of a tiny argument built (1 − x)(1 + x) exactly (1E−100000000: 25 s, 2 GB)
    [TestMethod, Timeout(Limit)]
    public void I15_AcosOfTinyArguments()
    {
        Assert.AreEqual("1.570796326794896619", S(Fast(() => FullDecimal.Acos(D("1E-100000000")))));
        Assert.AreEqual("1.570796326794896619", S(Fast(() => FullDecimal.Acos(D("-1E-100000000")))));
        Assert.AreEqual("1.5708", S(Fast(() => FullDecimal.Acos(D("1E-100000000"), 5, RoundingMode.Up))));
        Assert.AreEqual("1.5707", S(Fast(() => FullDecimal.Acos(D("1E-100000000"), 5, RoundingMode.Down))));
    }

#if NET8_0_OR_GREATER
    private static T GetE<T>() where T : System.Numerics.IFloatingPointConstants<T> => T.E;
    private static T GetPi<T>() where T : System.Numerics.IFloatingPointConstants<T> => T.Pi;
    private static T GetTau<T>() where T : System.Numerics.IFloatingPointConstants<T> => T.Tau;
#endif
}
