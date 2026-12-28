using System.Globalization;
using System.Text;

namespace FullNumerics.FloatTests;

/// <summary>
/// The golden vectors of FullFloat/vectors (design §10, stage 2): add, sub, mul, div, sqrt, fma
/// against MPFR, every one with an explicit precision and mode. The format is described in
/// FullFloat/tools/gen_vectors.py.
/// </summary>
[TestClass]
public class VectorTests
{
    internal static string VectorsDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "FullFloat", "vectors");
            if (File.Exists(Path.Combine(candidate, "add.txt"))) return candidate;
        }
        throw new InvalidOperationException("FullFloat/vectors not found above " + AppContext.BaseDirectory);
    }

    // "<precision>:<value>"
    internal static FullFloat Operand(string token)
    {
        int colon = token.IndexOf(':');
        int bits = int.Parse(token.Substring(0, colon), CultureInfo.InvariantCulture);
        return Value(token.Substring(colon + 1), bits);
    }

    // nan | inf | -inf | 0 | -0 | <m>:<e>, at the given precision (the value always fits it)
    internal static FullFloat Value(string token, int bits)
    {
        switch (token)
        {
            case "nan": return FullFloat.NaN.WithPrecision(bits);
            case "inf": return FullFloat.PositiveInfinity.WithPrecision(bits);
            case "-inf": return FullFloat.NegativeInfinity.WithPrecision(bits);
            case "0": return FullFloat.Zero.WithPrecision(bits);
            case "-0": return FullFloat.NegativeZero.WithPrecision(bits);
        }
        int colon = token.IndexOf(':');
        var m = FullInt.Parse(token.Substring(0, colon), CultureInfo.InvariantCulture);
        long e = long.Parse(token.Substring(colon + 1), CultureInfo.InvariantCulture);
        bool negative = m.IsNegative;
        var x = FullFloat.FromParts(negative, negative ? -m : m, e, bits);
        Assert.AreEqual(bits, x.Precision);
        return x;
    }

    // the value in the vectors' form (m odd)
    internal static string Show(FullFloat x)
    {
        if (FullFloat.IsNaN(x)) return "nan";
        if (FullFloat.IsInfinity(x)) return FullFloat.IsNegative(x) ? "-inf" : "inf";
        if (FullFloat.IsZero(x)) return FullFloat.IsNegative(x) ? "-0" : "0";
        var (m, e) = x.ToParts();
        return (FullFloat.IsNegative(x) ? "-" : "") + m.ToString(CultureInfo.InvariantCulture) + ":" + e.ToString(CultureInfo.InvariantCulture);
    }

    private static string Short(string s) => s.Length <= 200 ? s : s.Substring(0, 200) + "...";

    // every file twice: as the library runs it (the compact path where it applies), and with the
    // reference path forced
    private static void Run(string name, int operands, Func<FullFloat[], int, RoundingMode, FullFloat> op)
    {
        RunOnce(name, operands, op);
        FullFloat.ForceReferencePath = true;
        try { RunOnce(name + " (reference path)", operands, op); }
        finally { FullFloat.ForceReferencePath = false; }
    }

    private static void RunOnce(string label, int operands, Func<FullFloat[], int, RoundingMode, FullFloat> op)
    {
        string name = label.Split(' ')[0];
        int checks = 0, failures = 0;
        var text = new StringBuilder();
        foreach (string line in File.ReadLines(Path.Combine(VectorsDir(), name + ".txt")))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] t = line.Split(' ');
            Assert.AreEqual(operands + 4, t.Length, line);
            var mode = (RoundingMode)Enum.Parse(typeof(RoundingMode), t[0]);
            int bits = int.Parse(t[1], CultureInfo.InvariantCulture);
            var xs = new FullFloat[operands];
            for (int i = 0; i < operands; i++) xs[i] = Operand(t[2 + i]);
            string expected = t[operands + 3];
            string got;
            try
            {
                FullFloat r = op(xs, bits, mode);
                got = Show(r);
                if (r.Precision != bits) got += " at " + r.Precision + " bits";
            }
            catch (Exception ex) { got = ex.GetType().Name + ": " + ex.Message; }
            checks++;
            if (got == expected) continue;
            failures++;
            if (failures <= 15) text.AppendLine(Short(line)).AppendLine("    got " + Short(got));
        }
        Console.WriteLine($"{label}: {checks} checks, {failures} failures");
        Assert.IsTrue(checks > 1000, name + ": too few vectors");
        if (failures > 0) Assert.Fail($"{label}: {failures} of {checks} failed\n{text}");
    }

    [TestMethod] public void Add() => Run("add", 2, (x, bits, mode) => FullFloat.Add(x[0], x[1], bits, mode));
    [TestMethod] public void Sub() => Run("sub", 2, (x, bits, mode) => FullFloat.Subtract(x[0], x[1], bits, mode));
    [TestMethod] public void Mul() => Run("mul", 2, (x, bits, mode) => FullFloat.Multiply(x[0], x[1], bits, mode));
    [TestMethod] public void Div() => Run("div", 2, (x, bits, mode) => FullFloat.Divide(x[0], x[1], bits, mode));
    [TestMethod] public void Sqrt() => Run("sqrt", 1, (x, bits, mode) => FullFloat.Sqrt(x[0], bits, mode));
    [TestMethod] public void Fma() => Run("fma", 3, (x, bits, mode) => FullFloat.FusedMultiplyAdd(x[0], x[1], x[2], bits, mode));
}
