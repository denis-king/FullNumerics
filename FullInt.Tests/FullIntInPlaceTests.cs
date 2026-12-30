using System;
using System.Globalization;
using System.Numerics;
using FullNumerics;

namespace FullNumerics.Tests
{
    /// <summary>
    /// The in-place operations with the result among the operands (values, copies kept, no
    /// allocation), zero times a huge power, and the logarithms against BigInteger to the bit.
    /// </summary>
    [TestClass]
    public class FullIntInPlaceTests
    {
        private static FullInt F(BigInteger v) => (FullInt)v;
        private static BigInteger B(FullInt v) => (BigInteger)v;

        private static BigInteger Rand(Random rnd, int words)
        {
            var bytes = new byte[words * 8 + 1];
            rnd.NextBytes(bytes);
            bytes[words * 8] = 0;
            return new BigInteger(bytes) >> rnd.Next(64);
        }

        [TestMethod]
        public void ResultIsAnOperand()
        {
            var rnd = new Random(20261231);
            for (int i = 0; i < 20000; i++)
            {
                BigInteger a = Rand(rnd, rnd.Next(1, i % 20 == 0 ? 80 : 12)), b = Rand(rnd, rnd.Next(1, 14));
                if (rnd.Next(4) == 0) a = -a;
                if (rnd.Next(8) == 0) a = 0;
                int op = rnd.Next(6), k = rnd.Next(3) == 0 ? 64 * rnd.Next(12) : rnd.Next(800);
                // x with an array of its own, with leading zeros or without; y a copy that shares it, or not
                var x = new FullInt(0);
                if (rnd.Next(2) == 0) FullInt.Add(x, F(Rand(rnd, 20)), 1);
                FullInt.Add(x, F(a), 0);
                FullInt y = rnd.Next(4) == 0 ? new FullInt(x) : F(a), z = F(b);
                var mode = (RoundingMode)rnd.Next(7);
                bool first = rnd.Next(2) == 0;
                FullInt l = first ? x : z, r = first ? z : x;
                BigInteger want;
                switch (op)
                {
                    case 0: FullInt.ShiftLeft(x, x, k); want = a << k; break;
                    case 1: FullInt.ShiftRight(x, x, k); want = a >> k; break;
                    case 2: FullInt.And(x, l, r); want = a & b; break;
                    case 3: FullInt.Or(x, l, r); want = a | b; break;
                    case 4: FullInt.Xor(x, l, r); want = a ^ b; break;
                    default: want = B(FullInt.Divide(y, FullInt.One << k, mode)); FullInt.DivideByPow2(x, x, k, mode); break;
                }
                Assert.AreEqual(want, B(x), $"op {op}, a {a}, b {b}, k {k}, {mode}");
                Assert.AreEqual(a, B(y), "a copy changed");
                Assert.AreEqual(b, B(z), "the other operand changed");
            }
        }

#if NET8_0_OR_GREATER
        [TestMethod]
        public void ShiftsAndBits_AllocateNothing()
        {
            foreach (int bits in new[] { 100, 5000, 100000 })
            {
                // from 24 words in place only with 256-bit vectors (not on ARM: FullIntEngine.ShiftsInPlace)
                if (bits > 23 * 64 && !System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated) break;
                FullInt a = FullInt.One << bits, x = new FullInt(0), n = new FullInt(0), mask = a - 1;
                FullInt.Add(x, a, a);
                FullInt.Subtract(n, 0, a);
                void Round()
                {
                    FullInt.ShiftLeft(x, x, 13); FullInt.ShiftRight(x, x, 13);
                    FullInt.Or(x, x, mask); FullInt.Xor(x, x, mask); FullInt.And(x, x, x);
                    FullInt.DivideByPow2(n, n, 0, RoundingMode.HalfEven);
                }
                for (int i = 0; i < 50; i++) Round();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 20; i++) Round();
                Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before, $"{bits} bits");
            }
        }

        [TestMethod]
        public void Log_IsBigIntegers()
        {
            // .NET Framework's BigInteger rounds otherwise; ours is the same on both. To the bit up to
            // 31 bits. Above, the top 64 bits become a double: once rounded by an AVX-512 or ARM64
            // instruction, twice without one - and BigInteger's precompiled code does not use AVX-512
            // where ours, compiled on the machine, does (10^218 in base 2: the last bit)
            double[] bases = { Math.E, 10, 2, 16, 3, 0.5, 7.3 };
            void Check(BigInteger b)
            {
                var f = F(b);
                bool exact = b <= int.MaxValue;
                void Same(double want, double got, string what)
                {
                    if (exact || double.IsNaN(want) || double.IsInfinity(want)) Assert.AreEqual(want, got, what);
                    else Assert.IsTrue(Math.Abs(BitConverter.DoubleToInt64Bits(want) - BitConverter.DoubleToInt64Bits(got)) <= 2, $"{what}: {want:R}, {got:R}");
                }
                Same(BigInteger.Log(b), FullInt.Log(f), $"Log({b})");
                Same(BigInteger.Log10(b), FullInt.Log10(f), $"Log10({b})");
                foreach (var bv in bases)
                    if (bv != 2 || !b.IsPowerOfTwo) Same(BigInteger.Log(b, bv), FullInt.Log(f, bv), $"Log({b}, {bv})");
            }
            for (int i = 0; i < 2000; i++) Check(i);
            for (int k = 0; k < 400; k++) { var p = BigInteger.Pow(10, k); Check(p); Check(p - 1); Check(p + 1); }
            for (int k = 1; k < 400; k++) { var p = BigInteger.One << k; Check(p); Check(p - 1); Check(p + 1); }
            var rnd = new Random(20261230);
            for (int i = 0; i < 5000; i++) Check(Rand(rnd, rnd.Next(1, i % 10 == 0 ? 50 : 4)));
            Assert.AreEqual(1.0, FullInt.Log10(10));
            Assert.AreEqual(2.0, FullInt.Log10(100));
        }
#endif

        [TestMethod]
        public void Zero_TimesAHugePower_BuildsNothing()
        {
            var r = new FullInt(5);
            FullInt.ShiftLeft(r, 0, int.MaxValue);
            Assert.IsTrue(r.IsZero && r.value.Length < 10);
            FullInt.MultiplyByPow10(r, 0, int.MaxValue);
            Assert.IsTrue(r.IsZero && r.value.Length < 10);
            Assert.IsTrue((new FullInt(0) << int.MaxValue).IsZero && FullInt.MultiplyByPow10(0, int.MaxValue).IsZero);
        }

        [TestMethod]
        public void Parse_TheSameTextForBothSigns_IsPositive()
        {
            var nfi = new NumberFormatInfo { NegativeSign = "+", PositiveSign = "+" };
            Assert.AreEqual(BigInteger.Parse("+123", NumberStyles.Integer, nfi), B(FullInt.Parse("+123", NumberStyles.Integer, nfi)));
        }
    }
}
