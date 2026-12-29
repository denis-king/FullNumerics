namespace FullNumerics.FloatTests;

/// <summary>
/// The compact path (operands of one or two words, a result of at most 128 bits) against the
/// reference path, on random operands shaped to hit carries, cancellation, ties and far exponents,
/// in every mode and at every precision from 1 to 128.
/// </summary>
[TestClass]
[DoNotParallelize]
public class CompactTests
{
    private static readonly RoundingMode[] Modes =
    {
        RoundingMode.HalfEven, RoundingMode.HalfUp, RoundingMode.HalfDown, RoundingMode.Down,
        RoundingMode.Up, RoundingMode.Floor, RoundingMode.Ceiling,
    };

    private static ulong Next64(Random rng) => ((ulong)(uint)rng.Next() << 33) ^ ((ulong)(uint)rng.Next() << 11) ^ (uint)rng.Next();

    // a mantissa of up to 128 bits in an interesting shape
    private static FullInt Mantissa(Random rng)
    {
        int bits = rng.Next(5) == 0 ? rng.Next(1, 8) : rng.Next(1, 129);
        FullInt m;
        switch (rng.Next(7))
        {
            case 0: m = (FullInt.One << bits) - 1; break;                               // all ones
            case 1: m = FullInt.One << (bits - 1); break;                               // a power of two
            case 2: m = (FullInt.One << (bits - 1)) + rng.Next(4); break;               // just above one
            case 3: m = (FullInt.One << bits) - 1 - rng.Next(4); break;                 // just below
            default:
                m = (new FullInt(Next64(rng)) << 64) + new FullInt(Next64(rng));
                m >>= 128 - bits;
                m += FullInt.One << (bits - 1);
                break;
        }
        if (m.IsZero || m.IsNegative) m = FullInt.One;
        return m;
    }

    private static FullFloat Operand(Random rng, long exponent)
    {
        FullInt m = Mantissa(rng);
        return FullFloat.FromParts(rng.Next(2) == 0, m, exponent - (m.GetBitLength() - 1), 128);
    }

    private static void Compare(string what, FullFloat a, FullFloat b, Func<FullFloat, FullFloat, int, RoundingMode, FullFloat> op, int bits, RoundingMode mode)
    {
        FullFloat fast = op(a, b, bits, mode);
        FullFloat.ForceReferencePath = true;
        FullFloat slow;
        try { slow = op(a, b, bits, mode); }
        finally { FullFloat.ForceReferencePath = false; }
        string f = VectorTests.Show(fast), s = VectorTests.Show(slow);
        if (f != s || fast.Precision != slow.Precision)
            Assert.Fail($"{what} {mode} {bits} bits: {a} , {b}: compact {fast}, reference {slow}");
    }

    private static void RunMany(int seed, int count, Func<Random, long> gap, bool nearRange)
    {
        var rng = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            long ea = nearRange
                ? (rng.Next(2) == 0 ? FullFloat.MaxExponent - rng.Next(3) : FullFloat.MinExponent + rng.Next(3))
                : rng.Next(-200, 200);
            long eb = ea + gap(rng);
            if (eb > FullFloat.MaxExponent) eb = FullFloat.MaxExponent;
            if (eb < FullFloat.MinExponent) eb = FullFloat.MinExponent;
            FullFloat a = Operand(rng, ea), b = Operand(rng, eb);
            if (rng.Next(6) == 0) b = rng.Next(2) == 0 ? -a : a;                        // equal magnitudes
            int bits = rng.Next(4) == 0 ? new[] { 1, 2, 63, 64, 65, 127, 128 }[rng.Next(7)] : rng.Next(1, 129);
            RoundingMode mode = Modes[rng.Next(Modes.Length)];
            Compare("add", a, b, FullFloat.Add, bits, mode);
            Compare("sub", a, b, FullFloat.Subtract, bits, mode);
            if (!nearRange)
            {
                Compare("mul", a, b, FullFloat.Multiply, bits, mode);
                Compare("div", a, b, FullFloat.Divide, bits, mode);
            }
        }
    }

    [TestMethod] public void NearExponents() => RunMany(1, 60000, rng => rng.Next(-3, 4), false);
    [TestMethod] public void AroundTheWordBoundaries() => RunMany(2, 60000, rng => new[] { 63, 64, 65, 126, 127, 128, 129, 130, 190, 191, 192, 193 }[rng.Next(12)] * (rng.Next(2) * 2 - 1), false);
    [TestMethod] public void AnyGap() => RunMany(3, 60000, rng => rng.Next(-260, 261), false);
    [TestMethod] public void AtTheEndsOfTheRange() => RunMany(4, 30000, rng => rng.Next(-4, 5), true);

    // products and quotients that leave the range
    [TestMethod]
    public void MultiplyAndDivideAtTheEndsOfTheRange()
    {
        var rng = new Random(5);
        for (int i = 0; i < 30000; i++)
        {
            bool top = rng.Next(2) == 0;
            long ea = top ? 1 << 29 : -(1 << 29);
            long target = (top ? FullFloat.MaxExponent : FullFloat.MinExponent) + rng.Next(-3, 3);
            FullFloat a = Operand(rng, ea);
            int bits = rng.Next(3) == 0 ? rng.Next(1, 4) : rng.Next(1, 129);
            RoundingMode mode = Modes[rng.Next(Modes.Length)];
            Compare("mul", a, Operand(rng, target - ea), FullFloat.Multiply, bits, mode);
            Compare("div", a, Operand(rng, ea - target), FullFloat.Divide, bits, mode);
        }
    }

    private static T Reference<T>(Func<T> f)
    {
        FullFloat.ForceReferencePath = true;
        try { return f(); }
        finally { FullFloat.ForceReferencePath = false; }
    }

    [TestMethod]
    public void SquareRoot()
    {
        var rng = new Random(6);
        for (int i = 0; i < 150000; i++)
        {
            FullFloat x = FullFloat.Abs(Operand(rng, rng.Next(-40, 41)));
            if (rng.Next(5) == 0)                                                       // an exact square, or a hair off
            {
                FullFloat r = FullFloat.Abs(Operand(rng, rng.Next(-20, 21))).WithPrecision(rng.Next(1, 65), RoundingMode.Down);
                x = FullFloat.Multiply(r, r, 128, RoundingMode.Down);
                if (rng.Next(2) == 0) x = FullFloat.Add(x, FullFloat.FromParts(false, FullInt.One, x.Exponent - 127, 128), 128, rng.Next(2) == 0 ? RoundingMode.Up : RoundingMode.Down);
                if (rng.Next(3) == 0) x = FullFloat.Subtract(x, FullFloat.FromParts(false, FullInt.One, x.Exponent - 127, 128), 128, RoundingMode.Down);
            }
            int bits = rng.Next(4) == 0 ? new[] { 1, 2, 63, 64, 65, 127, 128 }[rng.Next(7)] : rng.Next(1, 129);
            RoundingMode mode = Modes[rng.Next(Modes.Length)];
            FullFloat fast = FullFloat.Sqrt(x, bits, mode);
            FullFloat slow = Reference(() => FullFloat.Sqrt(x, bits, mode));
            if (VectorTests.Show(fast) != VectorTests.Show(slow) || fast.Precision != slow.Precision)
                Assert.Fail($"sqrt {mode} {bits} bits: {x}: compact {fast}, reference {slow}");
        }
        // the ends of the range and of the mantissa
        foreach (long e in new long[] { FullFloat.MaxExponent, FullFloat.MaxExponent - 1, FullFloat.MinExponent, FullFloat.MinExponent + 1, 0, 1 })
            foreach (FullInt m in new[] { FullInt.One, (FullInt.One << 128) - 1, (FullInt.One << 64) - 1, (FullInt.One << 127) + 1, (FullInt.One << 128) - 2 })
                foreach (RoundingMode mode in Modes)
                    foreach (int bits in new[] { 1, 64, 127, 128 })
                    {
                        FullFloat x = FullFloat.FromParts(false, m, e - (m.GetBitLength() - 1), 128);
                        Assert.AreEqual(VectorTests.Show(Reference(() => FullFloat.Sqrt(x, bits, mode))), VectorTests.Show(FullFloat.Sqrt(x, bits, mode)), $"{x} {mode} {bits}");
                    }
    }

    [TestMethod]
    public void FusedMultiplyAdd()
    {
        var rng = new Random(7);
        int[] gaps = { 0, 1, -1, 2, -2, 63, 64, 65, 127, 128, 129, 130, 191, 192, 193, 255, 256, 257, 258, 319, 320, 321, 383, 384, 385, 386, 500, -63, -64, -65, -127, -128, -129, -130, -191, -192, -193, -255, -256, -257, -383, -384, -385, -500 };
        for (int i = 0; i < 200000; i++)
        {
            FullFloat a = Operand(rng, rng.Next(-30, 31)), b = Operand(rng, rng.Next(-30, 31));
            long ep = (long)a.Exponent + b.Exponent;
            long gap = rng.Next(3) == 0 ? gaps[rng.Next(gaps.Length)] : rng.Next(-140, 141);
            FullFloat c = Operand(rng, ep + gap);
            int k = rng.Next(8);
            if (k == 0) c = -FullFloat.Multiply(a, b, 128, RoundingMode.Down);                       // cancels the top of the product
            else if (k == 1) c = -FullFloat.Multiply(a, b, 128, RoundingMode.Up);
            else if (k == 2) c = -FullFloat.Multiply(a, b, rng.Next(1, 129), Modes[rng.Next(Modes.Length)]);
            int bits = rng.Next(4) == 0 ? new[] { 1, 2, 63, 64, 65, 127, 128 }[rng.Next(7)] : rng.Next(1, 129);
            RoundingMode mode = Modes[rng.Next(Modes.Length)];
            FullFloat fast = FullFloat.FusedMultiplyAdd(a, b, c, bits, mode);
            FullFloat slow = Reference(() => FullFloat.FusedMultiplyAdd(a, b, c, bits, mode));
            if (VectorTests.Show(fast) != VectorTests.Show(slow) || fast.Precision != slow.Precision)
                Assert.Fail($"fma {mode} {bits} bits: {a} , {b} , {c}: compact {fast}, reference {slow}");
        }
        // the ends of the range
        for (int i = 0; i < 20000; i++)
        {
            bool top = rng.Next(2) == 0;
            long ea = top ? 1 << 29 : -(1 << 29);
            long target = (top ? FullFloat.MaxExponent : FullFloat.MinExponent) + rng.Next(-3, 3);
            FullFloat a = Operand(rng, ea), b = Operand(rng, target - ea);
            long ec = Math.Max(FullFloat.MinExponent, Math.Min(FullFloat.MaxExponent, target + rng.Next(-3, 4)));
            FullFloat c = Operand(rng, ec);
            int bits = rng.Next(3) == 0 ? rng.Next(1, 4) : rng.Next(1, 129);
            RoundingMode mode = Modes[rng.Next(Modes.Length)];
            Assert.AreEqual(VectorTests.Show(Reference(() => FullFloat.FusedMultiplyAdd(a, b, c, bits, mode))), VectorTests.Show(FullFloat.FusedMultiplyAdd(a, b, c, bits, mode)), $"{a} {b} {c} {mode} {bits}");
        }
    }

    [TestMethod]
    public void TheCompactPathAllocatesNothing()
    {
#if NET8_0_OR_GREATER
        FullFloat a = (FullFloat)3, b = (FullFloat)7, r = a;
        for (int i = 0; i < 1000; i++) r = FullFloat.Sqrt(FullFloat.FusedMultiplyAdd(a, b, FullFloat.Abs((a * b + r) / b - a)));   // warm up
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) r = FullFloat.Sqrt(FullFloat.FusedMultiplyAdd(a, b, FullFloat.Abs((a * b + r) / b - a)));
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(0L, after - before);
        Assert.IsTrue(FullFloat.IsFinite(r));
#endif
    }
}
