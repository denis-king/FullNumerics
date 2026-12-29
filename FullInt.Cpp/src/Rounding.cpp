// Rounded division and the powers of 10, as FullInt.Core/FullIntEngine.Rounding.cs: a rounded
// quotient is the truncated one, moved one step away from zero when the mode asks for it; the
// halves are decided by comparing 2·|remainder| with |divisor| word by word, without a doubled copy.
#include <fullnumerics/FullInt.h>

#include <algorithm>
#include <bit>
#include <cstdint>
#include <stdexcept>
#include <vector>

namespace fullnumerics
{
using namespace detail;

namespace detail
{
const FullInt& Pow5Small(int64_t d);   // DecimalDigits.cpp
const FullInt& Pow5Big(int64_t d);      // the last one kept per thread
bool BelowHalfPow10(const FullInt& x, int k);
constexpr int64_t Pow5Cached = 1024;
}  // namespace detail

namespace
{

constexpr uint64_t SmallPow10[20] = {
    1ull, 10ull, 100ull, 1000ull, 10000ull, 100000ull, 1000000ull, 10000000ull, 100000000ull,
    1000000000ull, 10000000000ull, 100000000000ull, 1000000000000ull, 10000000000000ull,
    100000000000000ull, 1000000000000000ull, 10000000000000000ull, 100000000000000000ull,
    1000000000000000000ull, 10000000000000000000ull,
};
constexpr int Pow10Cached = 1024;

void CheckMode(RoundingMode mode)
{
    if (static_cast<unsigned>(mode) > static_cast<unsigned>(RoundingMode::Ceiling))
        throw std::out_of_range("FullInt: a rounding mode out of range");
}

void CheckExponent(int exponent)
{
    if (exponent < 0) throw std::out_of_range("exponent must be non-negative.");
}

// 10^k for k > 19: below Pow10Cached from a table made once (10^1023 is 54 words)
const FullInt& Pow10Small(int k)
{
    static const std::vector<FullInt> table = [] {
        std::vector<FullInt> t;
        t.reserve(Pow10Cached);
        t.emplace_back(1);
        for (int i = 1; i < Pow10Cached; i++) t.push_back(t.back() * 10);
        return t;
    }();
    return table[static_cast<size_t>(k)];
}

// 10^k from Pow10Cached on: the last one kept per thread
const FullInt& Pow10Big(int k)
{
    thread_local int lastExponent = -1;
    thread_local FullInt last;
    if (lastExponent != k)
    {
        last = detail::Pow5Big(k) << k;
        lastExponent = k;
    }
    return last;
}

bool RoundAway(RoundingMode mode, bool negative, int half, bool odd)
{
    switch (mode)
    {
    case RoundingMode::Down: return false;
    case RoundingMode::Up: return true;
    case RoundingMode::Floor: return negative;
    case RoundingMode::Ceiling: return !negative;
    case RoundingMode::HalfUp: return half >= 0;
    case RoundingMode::HalfDown: return half > 0;
    default: return half > 0 || (half == 0 && odd);   // HalfEven
    }
}

void StepAway(FullInt& q, bool negative)
{
    static const FullInt one(1), minusOne(-1);
    Add(q, q, negative ? minusOne : one);
}

// 2·r against d, magnitudes most significant first (normalized)
int CompareTwice(const uint64_t* r, size_t rn, const uint64_t* d, size_t dn)
{
    for (size_t j = std::max(rn + 1, dn); j-- > 0;)
    {
        uint64_t a = j < rn ? r[rn - 1 - j] << 1 : 0;   // word j (little-endian) of 2·r
        if (j > 0 && j - 1 < rn) a |= r[rn - j] >> 63;
        uint64_t b = j < dn ? d[dn - 1 - j] : 0;
        if (a != b) return a > b ? 1 : -1;
    }
    return 0;
}

thread_local FullInt scratch;   // a remainder or a shifted operand, briefly

}  // namespace

void Divide(FullInt& result, const FullInt& dividend, const FullInt& divisor, RoundingMode mode)
{
    CheckMode(mode);
    if (divisor.IsZero()) throw std::domain_error("division by zero");
    bool negative = dividend.IsNegative() != divisor.IsNegative();
    // |divisor| is needed after the division, which may write over it
    FullInt copy;
    const FullInt& d = &result == &divisor ? (copy = divisor) : divisor;
    FullInt& r = scratch;
    DivRem(result, r, dividend, d);
    if (r.IsZero()) return;
    auto rw = r.Words();
    auto dw = d.Words();
    int half = CompareTwice(rw.data(), rw.size(), dw.data(), dw.size());
    if (RoundAway(mode, negative, half, !result.IsEven())) StepAway(result, negative);
}

FullInt Divide(const FullInt& dividend, const FullInt& divisor, RoundingMode mode)
{
    FullInt r;
    Divide(r, dividend, divisor, mode);
    return r;
}

void MultiplyByPow10(FullInt& result, const FullInt& value, int exponent)
{
    CheckExponent(exponent);
    if (exponent <= 19)
    {
        Multiply(result, value, SmallPow10[exponent]);
        return;
    }
    if (value.IsZero())   // no power built
    {
        result = FullInt();
        return;
    }
    // (value·5^k)·2^k: the multiplier a third shorter than 10^k, the shift last (linear) - shifted
    // first, value took k/64 zero low words into the product (2 words · 10^2000: 1.34 µs -> 0.13);
    // the product into the scratch, so result may be value
    FullInt& s = scratch;
    if (exponent < detail::Pow5Cached) Multiply(s, value, detail::Pow5Small(exponent));
    else Multiply(s, value, detail::Pow5Big(exponent));
    ShiftLeft(result, s, exponent);
}

FullInt MultiplyByPow10(const FullInt& value, int exponent)
{
    FullInt r;
    MultiplyByPow10(r, value, exponent);
    return r;
}

namespace
{

// ---- a short quotient by 10^k: from the top words of the value, never 10^k whole ----
//
// 5^k in [lo, hi]·2^s, lo and hi of about W bits, so 10^k in [lo, hi]·2^t with t = s + k. With
// M = |m| >> t, |m| in [M·2^t, (M + 1)·2^t) and x = |m| / 10^k in [M / hi, (M + 1) / lo). With
// H = floor(2M / hi) and a nonzero remainder 2x > H; if also 2(M + 1) < (H + 1)·lo, 2x < H + 1:
// 2x strictly inside (H, H + 1), so the quotient is H >> 1, the remainder is not 0 and H's parity
// says above or below a half. Otherwise (exact multiples and halves of 10^k, and a few near them)
// undecided: the exact division. W = the quotient's bits + 128.
struct ShortQuotientScratch
{
    int k = -1;
    int64_t w = 0, s = 0;   // the bounds' width and scale
    FullInt lo, hi, m, t, h, r, a, c;
};
thread_local ShortQuotientScratch shortQuotient;

constexpr double Log2Of10 = 3.3219280948873623;
// below this the exact division by the cached 10^k is as fast or faster (here 140-200 ns at any
// length, there 85-300 ns up to 100 words, 300-640 at 256)
constexpr int64_t ShortQuotientFromBits = 100 * 64;

int64_t MagnitudeBits(CSpan w)
{
    return (int64_t)w.size() * 64 - std::countl_zero(w[0]);
}

// lo·2^s <= 5^k <= hi·2^s, lo of at least w bits (exact while 5^k fits); the last k kept. With the
// length limit k is above 1445 here (n >= 6400 bits, k·log2 10 >= 3n/4), past the cached powers.
// Two powerings, one cut down and one cut up at every step.
void Pow5Bounds(ShortQuotientScratch& c, int k, int64_t w)
{
    if (c.k == k && c.w >= w) return;
    c.k = -1;   // the key last: an exception below must not leave half-made bounds under it
    c.lo = FullInt(1);
    c.hi = FullInt(1);
    int64_t s = 0;
    FullInt& t1 = c.t;   // free until the division
    FullInt& t2 = c.h;
    for (int b = 31 - std::countl_zero((uint32_t)k); b >= 0; b--)
    {
        Multiply(t1, c.lo, c.lo);
        Multiply(t2, c.hi, c.hi);
        s *= 2;
        if ((k >> b) & 1)
        {
            Multiply(c.lo, t1, (uint64_t)5);
            Multiply(c.hi, t2, (uint64_t)5);
        }
        else
        {
            std::swap(c.lo, t1);
            std::swap(c.hi, t2);
        }
        int64_t bl = MagnitudeBits(c.lo.Words());
        if (bl > w)
        {
            int r = (int)(bl - w);
            ShiftRight(c.lo, c.lo, r);
            ShiftRight(c.hi, c.hi, r);
            Add(c.hi, c.hi, FullInt(1));   // the dropped bits rounded up
            s += r;
        }
    }
    c.s = s;
    c.w = w;
    c.k = k;
}

bool TryDivideByPow10Short(FullInt& result, const FullInt& value, int k, RoundingMode mode)
{
    CSpan v = value.Words();   // the magnitude, most significant first
    int64_t n = MagnitudeBits(v);
    if (n < ShortQuotientFromBits) return false;
    double qb = (double)n - k * Log2Of10;
    if (qb < -2 || qb > n / 4.0) return false;
    ShortQuotientScratch& c = shortQuotient;
    Pow5Bounds(c, k, (int64_t)std::max(qb, 0.0) + 128);
    int64_t t = c.s + k;

    // M = |m| >> t from m's top words (the magnitude whatever the sign; m read here only, so
    // result may be m)
    size_t ws = (size_t)(t >> 6);
    if (ws >= v.size()) return false;
    c.m = FullInt(false, CSpan(v.data(), v.size() - ws));
    ShiftRight(c.m, c.m, (int)(t & 63));

    ShiftLeft(c.t, c.m, 1);
    DivRem(c.h, c.r, c.t, c.hi);   // H = floor(2M / hi)
    if (c.r.IsZero()) return false;
    Add(c.t, c.h, FullInt(1));
    Multiply(c.a, c.t, c.lo);      // (H + 1)·lo
    Add(c.t, c.m, FullInt(1));
    ShiftLeft(c.c, c.t, 1);        // 2(M + 1)
    if (!(c.c < c.a)) return false;

    bool negative = value.IsNegative(), aboveHalf = !c.h.IsEven();
    ShiftRight(result, c.h, 1);
    if (RoundAway(mode, negative, aboveHalf ? 1 : -1, !result.IsEven())) Add(result, result, FullInt(1));
    if (negative) result = -result;
    if (c.m.Length() > 1024) c = ShortQuotientScratch();   // keep no long buffers per thread
    return true;
}

// ---- the exact quotient by 10^k = 5^k·2^k: (|m| >> k) / 5^k ----
//
// |m| = a·2^k + low and a = q·5^k + r5 give |m| = q·10^k + rem with rem = r5·2^k + low: the divisor
// about 30 % shorter than 10^k and the dividend k bits shorter. The half: 2·rem against 5^k·2^k,
// with d = 5^k - 2·r5 (odd, 5^k is): d >= 3 below; d <= -1 above; d = 1 as low against 2^(k-1),
// bit k - 1 of m and the bits under it.
// from 128 words 1.12-1.43x with 25-75 % of the digits cut, 64 about even, below it slower; at
// 10 000 words some shapes of the division lose (75 % cut 0.66x), so not past 8192 words (as C#)
constexpr uint32_t ViaPow5FromWords = 64, ViaPow5BelowWords = 8192;
thread_local FullInt pow5Remainder;

bool MagnitudeBit(CSpan w, int64_t j)
{
    int64_t wi = (int64_t)w.size() - 1 - (j >> 6);
    return wi >= 0 && ((w[(size_t)wi] >> (j & 63)) & 1) != 0;
}

bool MagnitudeAnyBelow(CSpan w, int64_t j)   // any bit in [0, j)
{
    int64_t full = j >> 6;
    for (int64_t i = 0; i < full && i < (int64_t)w.size(); i++)
        if (w[w.size() - 1 - (size_t)i] != 0) return true;
    int part = (int)(j & 63);
    return full < (int64_t)w.size() && part != 0 && (w[w.size() - 1 - (size_t)full] & ((uint64_t(1) << part) - 1)) != 0;
}

void DivideByPow10ViaPow5(FullInt& result, const FullInt& value, int k, RoundingMode mode)
{
    bool negative = value.IsNegative();
    CSpan w = value.Words();
    bool lowHalf = MagnitudeBit(w, k - 1), lowUnder = MagnitudeAnyBelow(w, k - 1);
    FullInt& a = scratch;
    size_t ws = (size_t)(k >> 6);
    if (ws >= w.size()) a = FullInt(0);
    else
    {
        a = FullInt(false, CSpan(w.data(), w.size() - ws));
        ShiftRight(a, a, k & 63);
    }
    const FullInt& p5 = k < detail::Pow5Cached ? detail::Pow5Small(k) : detail::Pow5Big(k);
    FullInt& r5 = pow5Remainder;
    DivRem(result, r5, a, p5);   // result = q >= 0 (value read above: result may be value)
    if (!r5.IsZero() || lowHalf || lowUnder)
    {
        CSpan pw = p5.Words();
        int half;
        if (CompareTwice(r5.Words().data(), r5.Length(), pw.data(), pw.size()) > 0) half = 1;   // d <= -1
        else
        {
            Add(r5, r5, FullInt(1));
            half = CompareTwice(r5.Words().data(), r5.Length(), pw.data(), pw.size()) < 0 ? -1   // d >= 3
                 : lowHalf ? (lowUnder ? 1 : 0) : -1;                                             // d = 1
        }
        if (RoundAway(mode, negative, half, !result.IsEven())) Add(result, result, FullInt(1));
    }
    if (negative) result = -result;
    if (a.Length() > 64) a = FullInt();   // keep no long buffers per thread
    if (r5.Length() > 64) r5 = FullInt();
}

}  // namespace

void DivideByPow10(FullInt& result, const FullInt& value, int exponent, RoundingMode mode)
{
    CheckMode(mode);
    CheckExponent(exponent);
    bool negative = value.IsNegative();
    if (exponent > 19 && detail::BelowHalfPow10(value, exponent))
    {
        // the quotient is 0 and |value| is below half of 10^k: no power, no division
        bool nonzero = !value.IsZero();
        result = FullInt(0);
        if (nonzero && RoundAway(mode, negative, -1, false)) StepAway(result, negative);
        return;
    }
    if (exponent > 19)
    {
        if (TryDivideByPow10Short(result, value, exponent, mode)) return;
        if (value.Length() >= ViaPow5FromWords && value.Length() < ViaPow5BelowWords) DivideByPow10ViaPow5(result, value, exponent, mode);
        else if (exponent < Pow10Cached) Divide(result, value, Pow10Small(exponent), mode);
        else Divide(result, value, Pow10Big(exponent), mode);
        return;
    }
    uint64_t p = SmallPow10[exponent];
    uint64_t rem = DivRem(&result, value, p);
    if (rem == 0) return;
    uint64_t rest = p - rem;   // 2·rem may not fit a word
    int half = rem > rest ? 1 : rem == rest ? 0 : -1;
    if (RoundAway(mode, negative, half, !result.IsEven())) StepAway(result, negative);
}

FullInt DivideByPow10(const FullInt& value, int exponent, RoundingMode mode)
{
    FullInt r;
    DivideByPow10(r, value, exponent, mode);
    return r;
}

// |value| >> exponent with value's sign; the round decided by bit exponent - 1 (the half) and any
// bit below it (more than half), without a division
void DivideByPow2(FullInt& result, const FullInt& value, int exponent, RoundingMode mode)
{
    CheckMode(mode);
    CheckExponent(exponent);
    bool negative = value.IsNegative();
    CSpan w = value.Words();   // the magnitude, most significant first
    auto bit = [&](int64_t j) {
        int64_t wi = (int64_t)w.size() - 1 - (j >> 6);
        return wi >= 0 && ((w[(size_t)wi] >> (j & 63)) & 1) != 0;
    };
    auto below = [&](int64_t j) {   // any bit in [0, j)
        int64_t full = j >> 6;
        for (int64_t i = 0; i < full && i < (int64_t)w.size(); i++)
            if (w[w.size() - 1 - (size_t)i] != 0) return true;
        int part = (int)(j & 63);
        return full < (int64_t)w.size() && part != 0 && (w[w.size() - 1 - (size_t)full] & ((uint64_t(1) << part) - 1)) != 0;
    };
    bool inexact = exponent > 0 && below(exponent);
    int half = !inexact ? 0 : bit(exponent - 1) ? (below(exponent - 1) ? 1 : 0) : -1;
    bool odd = bit(exponent);
    if (negative) result = -(Abs(value) >> exponent);
    else ShiftRight(result, value, exponent);   // into result's own words
    if (inexact && RoundAway(mode, negative, half, odd)) StepAway(result, negative);
}

FullInt DivideByPow2(const FullInt& value, int exponent, RoundingMode mode)
{
    FullInt r;
    DivideByPow2(r, value, exponent, mode);
    return r;
}

void DivRemByPow10(FullInt& quotient, FullInt& remainder, const FullInt& value, int exponent)
{
    if (&quotient == &remainder) throw std::invalid_argument("The quotient and the remainder must be different numbers.");
    CheckExponent(exponent);
    if (exponent > 19 && detail::BelowHalfPow10(value, exponent))
    {
        // the quotient is 0, the remainder the value itself (read before quotient is written)
        if (&remainder != &value) remainder = value;
        quotient = FullInt(0);
        return;
    }
    if (exponent > 19)
    {
        if (exponent < Pow10Cached) DivRem(quotient, remainder, value, Pow10Small(exponent));
        else DivRem(quotient, remainder, value, Pow10Big(exponent));
        return;
    }
    bool negative = value.IsNegative();
    uint64_t rem = DivRem(&quotient, value, SmallPow10[exponent]);   // quotient may be value
    remainder = FullInt(rem);
    if (negative && rem != 0) remainder = -remainder;
}

FullInt DivRemByPow10(const FullInt& value, int exponent, FullInt& remainder)
{
    FullInt q;
    DivRemByPow10(q, remainder, value, exponent);
    return q;
}

}  // namespace fullnumerics
