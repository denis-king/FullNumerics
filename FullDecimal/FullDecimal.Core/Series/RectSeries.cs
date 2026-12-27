using System;
using System.Collections.Generic;

namespace FullNumerics
{
    // Taylor-type series by rectangular splitting (stage 11f; design A18: the series on FullInt, no
    // FullDecimal types), for y = Y·2^(−W) in [0, 1/2), Y exact:
    //   factorial: Σ_{k<N} (±y)^k / (a(1)·…·a(k))        plain: Σ_{k<N} (±y)^k / a(k)
    // The powers Pᵢ = ⌊Pᵢ₋₁·Y / 2^W⌋, i ≤ m ≈ √N, are made once (pw keeps them for a second series of
    // the same y, as sin and cos); then blocks of m terms from the top, by Horner's rule in y^m. A block's
    // terms are Pᵢ times integer cofactors over one common divisor, so a block costs one full product and
    // one division by a short integer instead of m of each: about 2√N full products for N terms, which
    // makes fewer argument reductions pay (the callers' j ~ bits^(1/3)).
    // N from the tail: y^N / (the a part) ≤ 2^(−W−3), the tail within 1/4 unit (a(k) ≥ 1).
    // err: the result's units of 2^(−W), counted as it goes: Pᵢ is at most i − 1 units below y^i, each
    // partial Horner value is below 2·2^W (y < 1/2), each floor 1 unit.
    // first (X·2^(−W) in [0, 1]): the sum times x (sin = y·Σ, atan, atanh, sinh), within the same err.
    // the coefficients a(k) of a series, as a struct type parameter (inlined by the JIT, no delegate a term)
    internal interface ICoefficients { ulong A(long k); }

    internal readonly struct FactorialTerms : ICoefficients { public ulong A(long k) => (ulong)k; }                       // e^y
    internal readonly struct SinTerms : ICoefficients { public ulong A(long k) => (ulong)(2 * k) * (ulong)(2 * k + 1); }  // sin, sinh
    internal readonly struct CosTerms : ICoefficients { public ulong A(long k) => (ulong)(2 * k - 1) * (ulong)(2 * k); }  // cos
    internal readonly struct VersineTerms : ICoefficients { public ulong A(long k) => (ulong)(2 * k + 1) * (ulong)(2 * k + 2); }  // 1 − cos
    internal readonly struct OddTerms : ICoefficients { public ulong A(long k) => (ulong)(2 * k + 1); }                  // atan, atanh (plain)

    internal static class RectSeries
    {
        // a product of a series' short integers a(k): a word while it fits, then a FullInt (C++ RectCofactor);
        // a word times or into a FullInt is one pass, not a FullInt product or division (stage 11j)
        private struct Cofactor
        {
            public ulong Word;
            public FullInt? Big;

            public Cofactor(ulong w) { Word = w; Big = null; }

            public void Times(ulong a)
            {
                if (Big is null)
                {
                    ulong hi = FullHelper.BigMul(Word, a, out ulong lo);
                    if (hi == 0) { Word = lo; return; }
                    Big = new FullInt(Word);
                }
                FullInt.Multiply(Big, Big, a);
            }

            public readonly void MultiplyInto(FullInt r, FullInt x)
            {
                if (Big is not null) FullInt.Multiply(r, x, Big); else FullInt.Multiply(r, x, Word);
            }

            public readonly void DivideInto(FullInt q, FullInt x)
            {
                if (Big is not null) FullInt.DivRem(q, new FullInt(), x, Big); else FullInt.DivRem(q, x, Word);
            }
        }

        // a series this short, or this narrow, goes term by term: rectangular splitting pays when the full
        // products dominate the scalar steps (measured, stage 11f)
        internal const long ShortTerms = 16;
        internal const int MinBits = 512;

        private static readonly double Two500 = Math.Pow(2, 500), TwoM500 = Math.Pow(2, -500);

        public static FullInt Sum<TA>(FullInt Y, int W, bool alternate, bool plain, TA a, List<FullInt>? pw, out long err,
                                      FullInt? first = null) where TA : struct, ICoefficients
        {
            long ly = Y.GetBitLength() - W;             // y < 2^ly, ly ≤ −1
            // the plain count, an upper bound of the factorial one: 2^(ly·(n − 1)) ≤ 2^(−W−4), terms 0..n−1
            long n = (W + 4 + (-ly) - 1) / (-ly) + 1;
            if (!plain && n > ShortTerms && W >= MinBits)
            {
                // the first n with 2^(ly·n) / A_n ≤ 2^(−W−4), A_n kept as prodA·2^ea (exact enough: the
                // margin is a factor 2 against the 2^(−W−3) claimed)
                n = 1;
                double prodA = 1;
                long ea = 0;
                while (true)
                {
                    prodA *= a.A(n);
                    if (prodA > Two500) { prodA *= TwoM500; ea += 500; }
                    long arg = ly * n - ea + W + 4;
                    n++;
                    if (arg < -1000 || (arg <= 1000 && Math.Pow(2, arg) <= prodA)) break;
                }
            }
            if (n <= ShortTerms || W < MinBits) return TermByTerm(Y, W, alternate, plain, a, first, out err);

            int m = Math.Max(2, (int)Math.Round(Math.Sqrt(n)));
            if (m > n) m = (int)n;
            long blocks = (n + m - 1) / m;
            int top = blocks > 1 ? m : m - 1;
            pw ??= new List<FullInt>();
            if (pw.Count == 0) { pw.Add(FullInt.One << W); pw.Add(Y); }
            while (pw.Count <= top)
            {
                FullInt p = new FullInt(), pr = new FullInt();
                FullInt.Multiply(pr, pw[pw.Count - 1], Y);
                FullInt.ShiftRight(p, pr, W);
                pw.Add(p);
            }
            // the products and shifts into another object (FullInt's in-place forms of those cost more at a
            // few words; the sums in place cost the same or less: measured, stage 11h)
            FullInt acc = new FullInt(), x = new FullInt(), t = new FullInt(), t2 = new FullInt(), q = new FullInt();
            double e = 0;
            for (long b = blocks - 1; b >= 0; b--)
            {
                long bs = b * m;
                int cnt = (int)Math.Min(m, n - bs);
                // x = Σᵢ (±1)^i·Pᵢ·Qᵢ over d: factorial Qᵢ = a(bs+i+1)…a(bs+cnt−1), d = Q₀;
                // plain d = a(bs)…a(bs+cnt−1), Qᵢ = d / a(bs+i)
                x = new FullInt();
                double inner = 0;
                var d = new Cofactor(1);
                if (!plain)
                {
                    for (int i = cnt - 1; i >= 0; i--)
                    {
                        d.MultiplyInto(t, pw[i]);
                        if (alternate && (i & 1) != 0) FullInt.Subtract(x, x, t); else FullInt.Add(x, x, t);
                        if (i > 0) d.Times(a.A(bs + i));
                    }
                    double prod = 1;
                    for (int i = 2; i < cnt; i++)
                    {
                        prod *= a.A(bs + i - 1);
                        inner += (i - 1) / (prod * a.A(bs + i));
                    }
                }
                else
                {
                    for (int i = 0; i < cnt; i++) d.Times(a.A(bs + i));
                    for (int i = 0; i < cnt; i++)
                    {
                        if (d.Big is not null)
                        {
                            FullInt.DivRem(q, d.Big, a.A(bs + i));
                            FullInt.Multiply(t, pw[i], q);
                        }
                        else FullInt.Multiply(t, pw[i], d.Word / a.A(bs + i));
                        if (alternate && (i & 1) != 0) FullInt.Subtract(x, x, t); else FullInt.Add(x, x, t);
                        if (i >= 2) inner += (i - 1) / (double)a.A(bs + i);
                    }
                }
                if (b == blocks - 1)
                {
                    d.DivideInto(acc, x);
                    e = inner + 1;
                    continue;
                }
                // factorial: acc = (x·a(bs+m) + (±1)^m·⌊P_m·acc / 2^W⌋) / (d·a(bs+m))
                // plain:     acc = x / d + (±1)^m·⌊P_m·acc / 2^W⌋
                FullInt.Multiply(t2, pw[m], acc);
                FullInt.ShiftRight(t, t2, W);
                bool minus = alternate && (m & 1) != 0;
                if (!plain)
                {
                    ulong am = a.A(bs + m);
                    FullInt.Multiply(t2, x, am);
                    if (minus) FullInt.Subtract(t2, t2, t); else FullInt.Add(t2, t2, t);
                    double da = am;
                    for (int i = 1; i < cnt; i++) da *= a.A(bs + i);
                    d.Times(am);
                    d.DivideInto(acc, t2);
                    e = (e + 2.0 * (m - 1) + 1) / da + inner + 1;
                }
                else
                {
                    d.DivideInto(acc, x);
                    if (minus) FullInt.Subtract(acc, acc, t); else FullInt.Add(acc, acc, t);
                    e = e + 2.0 * (m - 1) + 1 + inner + 1;
                }
            }
            err = (long)Math.Ceiling(e * 1.0001) + 2;
            if (first is not null)
            {
                // x·acc: acc's error times x ≤ 1, the floor
                FullInt.Multiply(t, acc, first);
                FullInt.ShiftRight(acc, t, W);
                err += 1;
            }
            return acc;
        }

        // a short series term by term until a term floors to 0: a factorial term t_k = ⌊⌊t_{k−1}·Y / 2^W⌋ / a(k)⌋
        // is within 4 units (2 floors, the previous error times y / a(k) ≤ 1/2), a plain term ⌊P_k / a(k)⌋
        // within 3 (P_k within 2: its floor and the previous error times y); the first zero term is then below
        // 5 units and the rest below 5 more (y < 1/2). With first: t₀ = X, the terms x·y^k/… directly (x ≤ 1:
        // the same errors)
        private static FullInt TermByTerm<TA>(FullInt Y, int W, bool alternate, bool plain, TA a, FullInt? first, out long err) where TA : struct, ICoefficients
        {
            // the product and the shift into the other object of a pair: FullInt's in-place forms of those cost
            // more at a few words (the division and the sum in place cost the same or less: measured, stage 11h)
            FullInt sum = first is not null ? new FullInt(first) : FullInt.One << W;
            FullInt p = new FullInt(sum), pNext = new FullInt(), t = plain ? new FullInt() : p;
            if (plain && a.A(0) != 1) FullInt.DivRem(sum, sum, a.A(0));
            long k = 1;
            for (; ; k++)
            {
                FullInt.Multiply(pNext, p, Y);
                FullInt.ShiftRight(p, pNext, W);
                FullInt term;
                if (!plain) { FullInt.DivRem(p, p, a.A(k)); term = p; }
                else { FullInt.DivRem(t, p, a.A(k)); term = t; }
                if (term.IsZero) break;
                if (alternate && (k & 1) != 0) FullInt.Subtract(sum, sum, term); else FullInt.Add(sum, sum, term);
            }
            err = 4 * k + 12;
            return sum;
        }
    }
}
