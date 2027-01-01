# FullFloat: design

Status: **agreed 2026-12-28 (fourth draft): the architecture and the plan are accepted by the owner; stages
1-3 can start.** Stage 1 is written (FullFloat/, branch dev/float: the slow core, the compact path to 128 bits,
the mixed operators, MPFR vectors); stage 3 has not started, the figures of §8 are a throwaway probe's. §1-§10 are the current design, each rule once;
§9 is the table of decisions. The appendix keeps how the decisions were reached (six review rounds by independent
sessions, the claims checked against the code); **where the appendix differs from §1-§10, it is superseded.**

FullFloat is the third member of the FullNumerics family: binary floating point with a precision
chosen by the user, on top of FullInt. In one line: **FullDecimal is to `decimal` what FullFloat is to
`double`.**

Agreed before this document (FULLDECIMAL_DESIGN §6, §8, O16): binary scale, precision in bits, the reference
and rival is MPFR; a package of its own (`FullFloat`, port `fullfloat`, folder `FullFloat/`) that depends on
FullInt; the same `RoundingMode`; the resource rule. How the conversions with FullDecimal are done, and
whether that needs a dependency on it, is F9 (§5, §9); the earlier "the younger type defines them" is
reviewed there. FULLDECIMAL_DESIGN §8's "same API and
interfaces as FullDecimal" is stale: §1 and §5 here replace it.

---

## 1. The idea

| | FullDecimal | FullFloat |
|---|---|---|
| value | m × 10^(−scale) | ±m × 2^e |
| for | money, exact decimal fractions, text | long computations, science, an accurate reference to check `double` results against |
| `+ − ×` | exact, the length grows | **rounded to the precision, the length is constant** |
| precision | an argument of the inexact operations | **a property of the value** |
| 0.1 | exact | rounded |
| scaling | × 10^k: a multiplication | a shift, or only the exponent |
| behaves like | `decimal` (throws) | `double` (IEEE 754: ±0, ±∞, NaN) |

The constant length is the reason for the type. `x = x * x + c` a thousand times grows without limit in
FullDecimal; in FullFloat each step costs the same.

## 2. Principles

1. **Every result is correctly rounded**: the exact mathematical result, rounded once to the precision by
   the mode. For `+ − × ÷ √`, fused multiply-add and conversions, and for all functions (Ziv's strategy,
   as in FullDecimal). So the reference is MPFR bit for bit, not "close to".
2. **Deterministic**: the same bits on every CPU, kernel, platform, in C# and C++. No `double` that can
   change a result, no global or ambient precision setting (FullDecimal's O4).
3. **The precision is always known**: from the operands or from an explicit argument (§4).
4. **Speed comes from FullInt.** No native library of its own. The mantissa arithmetic (§6) is FullFloat's
   own code over FullInt's public integer word operations; what is missing there goes into FullInt under an
   integer meaning.
5. **Behaves like `double` where they overlap**: special values, comparisons, `ToString`, .NET names.
6. Values are immutable, the API is extend-only, C# leads and C++ follows. **For this type's start C++
   comes with stage 5** (the owner, 2026-12-28): the slow core will be reworked often and is not written
   twice; from stage 5 on C++ follows in the same stage, as in the family.
7. **The family's word order is most significant word first**, and FullFloat is built as FullDecimal is: its
   own arithmetic in its own package, on FullInt's public API, dependency `>=`, no lockstep.

## 3. Representation

### 3.1 The model

```
value = (−1)^s × 1.xxxx… × 2^E        the mantissa M is the binary fraction 1.xxxx…, in [1, 2)
M: k words, most significant first, the top bit of the first word always set
p: the precision in bits, carried by the value (§4)
```

As an integer of k words, value = ±M × 2^(E − 64k + 1). Example: 3.0 = 1.1₂ × 2^1 is the one word
`C000000000000000` with E = 1, at any precision.

Invariants (zero, ∞ and NaN aside):
1. the top bit of the first word is set, so E is `ILogB`;
2. **the value is representable at its precision**: the bits below position p are zero, so k ≤ ceil(p / 64);
3. **the length and the precision are independent** below that bound: k may be less than ceil(p / 64), the
   missing low words are zeros. The precision says where to round, the length how many words are kept;
4. the last word is not zero (the canonical length: one value, one form; §3.2).

A conversion from an integer never breaks invariant 2: a long integer gets a precision as long as itself
(§4), so `Precision` never lies and `x.WithPrecision(x.Precision)` is always the identity.

What follows:
- the rounding position is always bit p from the top, in word (p − 1) / 64, whatever the length; for p a
  multiple of 64 there is no mask;
- a product of two fractions of [1, 2) is in [1, 4): a shift by 0 or 1 bit, not by an arbitrary count;
- "the top words" is a prefix of the array;
- short values are cheap: `x * 3` at 1000 bits is 16 words by 1. Operands of different lengths are an
  ordinary case anyway (a 128-bit value times a 1000-bit one);
- the length of a result is the natural length of the exact result (ka + kb words for a product, the known
  shift for a sum or a difference), capped at ceil(p / 64), then trailing zero words dropped (the last word
  alone is tested, repeated while it is zero; whether that pays is measured in stage 3: if not, invariant 4
  goes and equality compares by the common prefix);
- equality and order are by value;
- **the hash** is by value, FullDecimal's construction without a division: with P = 2^61 − 1, 2^61 ≡ 1, so
  M mod P is a fold of the words and 2^e mod P is 2^(e mod 61); hash = ±(M mod P) · 2^((E − 64k + 1) mod 61)
  mod P, the modulus taken non-negative (C#'s `%` is not). Zero hashes to 0 for both signs, NaN to one constant, ±∞ to two. It does not depend on the length or
  the form. (FullInt's own hash takes every word and is not used.)

Rejected: M of exactly p bits (a bit shift of the whole number in every operation unless 64 | p); M odd
(trailing zeros counted and shifted out every time); M as an unrounded integer of any length (FullDecimal's
model); the length derived from the precision (the first draft); a mantissa longer than its precision says
(the third draft: `Precision` would lie).

### 3.2 The C# struct

```csharp
public readonly struct FullFloat          // 32 bytes in a 64-bit process (28 in 32-bit); 24 with a 64-bit compact form (F6)
{
    private readonly ulong[]? _big;       // null = compact: M of 1 or 2 words, or a special value
    private readonly ulong    _hi, _lo;   // compact M, top bit of _hi set
    private readonly int      _exp;       // E
    private readonly uint     _ps;        // precision << 2 | reserved << 1 | sign (§4)
}
```

- Up to 128 bits (38 digits): no allocation at all. This is where most uses beyond `double` live.
- **The form follows the length, not the precision**: a mantissa of one or two words is compact at any
  precision, so 3.0 at 1000 bits allocates nothing. **Canonical: k ≤ 2 ⇔ compact** (with invariant 4 a value
  has one length, hence one form); a one-word value has `_lo == 0`.
- Above the compact form the value owns its words (`ulong[]`): one heap object for a value. The array is
  never changed after the value is built.
- **Special values need no flag**: a normal M has the top bit set, so `_hi == 0` in the compact form means
  special, and `_lo` says which: 0 zero, 1 infinity, 2-15 reserved (symbolic constants, §4), anything else
  NaN.
- **`default(FullFloat)` is +0 at the default precision**: the field stores the difference from the
  default, so the all-zero struct reads the default without a branch and each precision has one encoding.
  `Precision` never returns 0.
- **Torn reads** (FullDecimal's invariant 1: a wrong but valid value, never a crash): a tear may pair
  `_hi == 0` with any `_lo`; in the big form a mantissa longer than `_ps` implies must not index out of range.
- **The compact arithmetic lives in FullFloat** (as FullDecimal's `Compact96`): two words and a widening
  product. On netstandard2.0 there is no `Math.BigMul(ulong, ulong, out ulong)`: `FullHelper.cs` is linked,
  as FullDecimal does. A test hook forces the big path at k ≤ 2 and compares.
- The hot path rules of FULLDECIMAL_DESIGN §2.2 apply (one return point per operator, a straight-line
  constructor, slow paths not inlined).
- `[DebuggerDisplay]`: the value and the bits, in a cheap form (hexadecimal with the binary
  exponent) so that a watch window never starts a long decimal conversion (§5, text).

### 3.3 The C++ class

Two candidates, stage 3 measures:
- **own storage with 2-4 inline words**: 32-48 bytes, the same compact rule as C#. Natural here: FullInt has
  no public writable access to its words, and the arithmetic is FullFloat's own;
- a FullInt inside (8 inline words, nothing allocated up to 512 bits): 80 + 8 = 88 bytes for every value,
  64-bit ones too; arrays of values are the scientific use.

In both the sign is kept beside the precision, as in C# (a FullInt cannot carry the sign of a zero), and the
special values have their own encoding. Same values, same results as C#. Plain values, no expression
templates; `Add(r, a, b)`, `Multiply(r, a, b)`, … for hot loops. The sources are split per C# file from the
start.

### 3.4 The exponent

`int`, with a limit near 2^30 (about 10^(±323 million)). **The arithmetic on exponents is done in 64 bits and
the range is checked once per operation**: with |E| ≤ 2^30 the sum of two exponents is 2^31, one past `int`
(signed overflow is undefined behaviour in C++), and the integer view E − 64k + 1 leaves `int` too. Working
limits for stage 1: −2^30 ≤ E ≤ 2^30 − 2, MPFR's default range in this convention, set explicitly in the
vector generator. The final limits are F7; they also weigh the cost of text at the limit (§5).

Beyond the range, by the mode as MPFR documents it: overflow gives ±∞, or the largest finite number of the
precision when the mode rounds toward zero on that side; underflow gives ±0 or the smallest number, by the
mode; the nearest modes at the underflow boundary (below half the smallest number, and the tie) are pinned by
vectors, HalfUp and HalfDown included. No subnormals. FullDecimal reaches further in magnitude (10^(±10^9)),
so a conversion from its extremes may overflow to ∞.

## 4. Precision

**The value carries its precision** (as an MPFR variable does), in bits. **The larger of the two wins**, and
that is the whole rule (rule N; decided by the owner 2026-12-28 after review round 5; how it was reached and
the alternatives Y and P: appendix A.3-A.5).

| Operation | Precision of the result |
|---|---|
| `a + b`, `a * b`, `a / b`, `Pow(x, y)`, `Atan2`, `Hypot`, `Log(x, base)` | the larger of the operands' |
| `FusedMultiplyAdd(a, b, c)` | the largest of the three, one rounding |
| `Sum`, `Dot` over spans | the largest over all elements; an empty span: zero at the default. An overload with `bits` beside it |
| `Sqrt(x)`, `Sin(x)`, …, `Pow(x, int)`, `RootN(x, n)` | that of `x` |
| `x * 3`, `x + n`, `x * 0.1m` (integer and `decimal` overloads) | that of `x`: the operand is exact, the result is rounded once to `x`'s precision |
| **exact operations**: `-x`, `Abs`, `CopySign(x, y)`, `ScaleB` in range; `Floor` / `Ceiling` / `Truncate` / `Round` to an integer | no rounding to the precision: that of `x` (`CopySign` takes only the sign of `y`) |
| `Min` / `Max` / `Clamp` | the selected value **at the larger of the precisions** (raising a precision never rounds, so they stay exact, and the precision does not depend on the data) |
| `%`, `Ieee754Remainder` | the larger; the exact result always fits it |
| comparisons | none |
| `BitIncrement` / `BitDecrement`, an ulp | at `x`'s precision |
| `Add(a, b, bits, mode)`, `Exp(x, bits, mode)`, `x.WithPrecision(bits, mode)`, `Parse(text, bits)`, `Pi(bits)` | exactly `bits` |
| `Add(a, b, mode)`, … (a mode without `bits`) | the larger of the operands' |
| from every integer type, `Int128` / `UInt128`, FullInt | the value exactly; **p = max(D, the bit length of its magnitude)** |
| from `double` / `float`; `FromDouble(d)` | the value exactly; p = D. `FromDouble(d, bits, mode)`: `bits` |
| `default`, `Zero`, `One`, `NegativeZero`, `NaN`, the infinities; `Pi`, `E`, `Tau` without an argument; `Parse(text)`; generic `CreateChecked` from `decimal` / FullDecimal | D |
| from `decimal`; from a decimal value given by its parts (FullDecimal: F9) | a named `FromDecimal(…, bits, mode)`: `bits`. There is no cast: a decimal fraction is not a binary value. The generic `CreateChecked` from `decimal`: D, half-even |
| `Epsilon` | 2^Emin at every precision (.NET's meaning: the smallest positive value; no subnormals) |
| `MaxValue`, `MinValue`; `Ulp(x)`, `MachineEpsilon(bits)` | depend on the precision: methods with `bits`; the generic members at D |
| a computed zero, ∞ or NaN | as the rows above give |
| `x.Precision` | always ≥ 1 |

D is the default precision: 128 bits, `DefaultPrecision`: read-only, a constant of the library's version (a
working value: F3).

- **Everything nobody gave a precision to has D**: integers, a `double`, the constants, `Parse(text)`. One
  sentence for the user: "the larger wins; what you did not size is 128 bits".
- The rule is associative and commutative (a maximum): the precision of an expression does not depend on
  its grouping. Its value may: intermediates round.
- **A long integer keeps every bit**: p = max(D, its length), and since the larger wins, `big200 + 1` is
  exact at 200 bits; the precision does not grow without bound: it is the maximum over the inputs. The
  bit length counts trailing zeros: `(FullFloat)(FullInt.One << 5000)` has p = 5001 with a one-word mantissa
  (the equal `ScaleB(One, 5000)` has 128). A FullInt past the precision limit throws by the resource rule.
- `x + Zero` and `x * One` are identities in value; they raise a precision below D to D (`x + 0`, the integer
  overload, changes nothing).
- **The integer and `decimal` overloads differ from a conversion below D, on purpose**: `x24 * 3` has 24 bits
  (as MPFR's operations with a machine integer), `x24 * (FullFloat)3` has 128. **They agree when the integer
  fits `x`'s precision; a longer FullInt is rounded by the overload** (`x128 + big200` has 128 bits,
  `x128 + (FullFloat)big200` has 200): to keep every bit, convert first. A trap when a literal is moved into a
  FullFloat variable below D.
- API: `bits` in every signature (FullDecimal's `digits` cannot be confused with it), the argument order
  `(…, bits, mode)`, and `FullFloat.BitsForDigits(50)` for those who think in digits.
- Equality, order and the hash are by value; the precision does not take part. Two equal values may print
  differently by precision: `(FullFloat)0.1` prints the 39 digits that are shortest at 128 bits, which shows
  what a `double` 0.1 is.
- `Parse(text)` rounds
  a long text to D, where `(FullFloat)FullInt.Parse(text)` keeps every bit. JSON, the bytes and a round-trip
  text carry the precision: F8.
- The rule is one function, `ResultPrecision(a, b)`. One bit of `_ps` stays reserved (§3.2), so that a flag
  can be tried without a change of layout.

**The price of the rule, to be said early in the documentation:**
- *a computation below D creeps up to D.* A value sized at 53 bits times `Pi`, `One / 3` or an integer
  that came through a variable has 128 bits, 53 of them right. Nothing is lost; the cost is digits
  that mean nothing and a little speed (53 and 128 bits are both the compact form: 8.2 against 10.0 ns for a
  product in §8). Who works below D sizes the constants: `Pi(53)`, or the overloads with `bits`.
  Generic code (`T.One`, `T.Pi`, `T.CreateChecked(3)`) cannot, and runs at D or above;
- *precision says how many bits are stored, not how many are right.* `FullFloat third = FullFloat.One / 3`
  has 128 bits; multiplied by a 1000-bit value it gives a 1000-bit result with 128 right bits; `One / 3 * x`
  against `x / 3`. The C++ operator wrappers over MPFR have the same rule (the larger of the operands, a
  default for what is unsized); in MPFR itself the destination, which the user sized, sets the precision;
- *a long integer brings its length as the precision.* The conversion keeps every bit (the owner's
  requirement: an integer passes without loss), so `(FullFloat)(FullInt.One << 5000)` has 5001 bits, that
  value divided by 3 has 5001 too, and `(FullFloat)Factorial(1000)` has 8530: the whole expression after it
  runs at that size. The values are right; the cost is time and memory where 128 bits may have been
  expected. Who wants the integer at a chosen precision says so, and the rounding is seen in the code:
  `((FullFloat)n).WithPrecision(128)` now, a conversion with `bits` at stage 4 (audit 2026-12-29, M20);
- *generic code runs at D unless an input is sized.* The sum of `T.One / T.CreateChecked(k)` has 128 bits
  whatever the caller wanted; seeded at 1000 bits it stores 1000 with 128 right.

For the named constants there is a cure of the second point, reserved and not designed: `Pi`, `E`, `Tau`,
`Ln2` without an argument held as a symbol (the reserved values of `_lo`, §3.2) and computed at the precision
of the computation they enter; then `x1000 * T.Pi` is right to 1000 bits. It does not reach
`T.Pi / T.CreateChecked(180)`, which collapses the symbol to 128 bits first.

**The purpose "a reference for `double`" and what serves it.**
- *An accurate reference to check a `double` result against* (the purpose of §1) needs no ceremony: convert
  the doubles (exact, 128 bits), compute, `(double)result` (correctly rounded, subnormals too). A product of
  two converted doubles is exact (106 bits); `acc = 0; acc += d` runs at 128.
- *Bit-for-bit emulation of binary64 arithmetic* is possible and fragile: every input as
  `FromDouble(d, 53)`, constants only as `a * 2`, `FromDouble(0.5, 53)`, `Pi(53)`, the accumulator from
  `Zero.WithPrecision(53)`; one `One`, `Zero`, `(FullFloat)n`, `Pi`, `Parse(text)` or any generic `T.…` lifts
  everything after it to 128, silently; and there are no subnormals. Per operation it is simpler:
  `(double)(x op y)` on converted doubles at D gives the IEEE result of one `+ − × ÷ √` (pinned by a test on
  30 000 pairs, subnormal results included: 128 bits are more than 2 · 53 + 2). **Not so for the fused
  multiply-add**: its exact result may need over 2000 bits (a product near 2^-1074 plus an addend near
  2^1023), so at D, and at `bits: 53` too when the result is subnormal, the conversion rounds a second time
  and the last bit may differ; only the exact result converts right: `FusedMultiplyAdd(x, y, z, 4400)` for
  doubles (audit 2026-12-29, M20). The list of exceptions from arithmetic is in §5: bad arguments, the
  resource rule, `Sign` of NaN, a null FullInt in an operator or an ordering.
- **The designated cure for work below D and for generic code: a fixed-precision wrapper, later**
  (`FullFloat<TBits>` on net8, or a sample struct whose operators call `Add(a, b, 53, mode)`): no hidden
  state. **What it asks of stage 4: every operator, function, constant, conversion and `Parse` has an
  overload with `bits`**, so that the wrapper needs only the public API.

**Alternatives, kept for a later trial** (the owner: "we do N; the others can be tried later"; in branches of
their own, on the programs of stage 4's experiment):
- *Y, a flag "the precision was chosen / is the default's"; a default precision yields to a chosen one.*
  Cures the creep below D for every constant. Its price: below D it is "the smaller wins"; an accumulator
  `acc = 0; acc += v` with `v` chosen at 53 bits runs at 53 for ever and loses bits of the accumulator; a
  long integer rounds in `big200 + 1`; a user's function that re-rounds its result changes the flag. The
  owner chose Y first (2026-12-28) and changed to N after review round 5;
- *P, "exact values"*: an integer has no precision of its own. A cliff (`One / 4` exact, `One / 3` 128 bits)
  and the same accumulator trap.

Rejected: *an ambient context* (Python, Julia): the result depends on hidden state, against principle 2;
*the precision as a type parameter* (`FullFloat<P256>`): no precision chosen at run time, none on
netstandard2.0; may be added later over the same core; *the smaller of the two*: loses digits silently.

## 5. Semantics

- **IEEE 754 values, no exceptions from arithmetic**: 1/0 = ∞, 0/0 = NaN, √(−1) = NaN, ln 0 = −∞, −0 exists
  and equals +0. `NaN == NaN` is false, `NaN.Equals(NaN)` true, as `double`. The sign of an exact zero result
  (x − x, the fused multiply-add) by the mode, as IEEE. Exceptions only for bad arguments (`bits < 1`) and the
  resource rule (`OverflowException`, as FullDecimal). **Special values are part of stage 1**: no operator
  can be written without them.
- This opens `IFloatingPointIeee754<T>` with the function interfaces (net8), closed to FullDecimal for want
  of a NaN: generic code written for `double` runs on FullFloat.
- Default rounding `HalfEven`; all seven modes in the explicit overloads, with `bits` or without (§4).
  Whether `MidpointRounding` overloads are added as in FullDecimal: stage 4.
- **Conversions in:** implicit and exact from every integer type, each with its own operator (with `long`
  and `ulong` alone a `uint` would be ambiguous), from `Int128` / `UInt128` and from FullInt, as FullDecimal;
  a named conversion with `bits` and a mode for a rounded one. From `double` / `float`: exact, **explicit for
  now** (F4: to be reconsidered toward implicit by stage 4's experiment), and `FromDouble`. From `decimal`: a
  named `FromDecimal(value, bits, mode)`, no cast. **With FullDecimal (F9): no reference between the packages**
  (decided); the working form, open until stage 4, is neutral parts over FullInt: `FullFloat.FromDecimal(FullInt unscaled, int scale, bits,
  mode)` (m / 10^s rounded once: the core `Parse` needs anyway), `x.ToDecimalParts()` → `(FullInt unscaled,
  int scale)`, exact, and a rounded `ToDecimalParts(digits, mode)`; NaN and ∞ throw. FullDecimal has the
  other half already (a constructor from `(FullInt, scale)`, `Mantissa`, `Scale`). A program that converts
  has both packages, and writes one line: `FullFloat.FromDecimal(d.Mantissa, d.Scale, bits, mode)`,
  `var (m, s) = x.ToDecimalParts(); new FullDecimal(m, s)`.
- **Mixed operators** (F4's helpers): comparisons with `double` (exact, nothing is converted); arithmetic
  with `decimal` (`x * 0.1m`: the exact decimal value, one rounding at `x`'s precision: C#'s literal for a
  decimal constant, right at any precision, up to 28 digits); C++: an `explicit` constructor from `double` and
  a literal `0.1_ff` that receives the text. **The operator list is gated by a compile-only test in stage 1**:
  {every integer type, `Int128`, `float`, `double`, `decimal`, FullInt} × {`+ − × ÷`, the
  comparisons}, under both variants of F4 (with implicit integers and `decimal` operators, `x * someUlong` is
  ambiguous unless `(FullFloat, ulong)` exists; with an implicit `double` beside `double` operators, `x < 1`
  would go through a `double`).
- **Conversions out:** to `double` / `float` correctly rounded, subnormals too. FullFloat → FullDecimal is
  exact in value when the resource rule and FullDecimal's scale limit permit: the scale needed is p − 1 − E,
  past `MaxScale` for E near −2^30.
- **The modes against MPFR.** FullInt's `RoundingMode` has seven; MPFR has five. `HalfUp` and `HalfDown` have
  no counterpart: the generator derives them (p + 1 bits toward zero and the ternary; a tie is "exact at p + 1
  with the last bit set"), at the underflow boundary too. The names differ: FullInt's `Up` is away from zero,
  MPFR's RNDU is toward +∞; the table of the mapping is written with the generator, and the slow core's tests
  need it from the first day. At p = 1 the half-even tie is pinned by vectors.
- **Text:** `ToString()` gives the shortest decimal that reads back to the same value at the same precision,
  as `double` does; `"E50"` etc. are correctly rounded. `Parse(text, bits, mode)` is correctly rounded for any
  length. **`Parse(x.ToString())` returns x only at the default precision**; otherwise
  `Parse(text, x.Precision)` (FullDecimal promises the plain round trip; here it cannot hold): a round-trip
  format that carries the precision belongs to the first release (F8). "Shortest" has no MPFR
  reference: the generator defines it (the shortest digit string inside the rounding interval, the nearest to
  x among those; the interval is asymmetric at powers of two) and computes it in exact rationals. Culture: as
  FullDecimal settled it (its §24); to restate here in stage 4.
- **Resource rule:** as FullDecimal, a constant limit checked before allocating (`Sin(2^1000000)` needs a
  million bits of π), stated in bits. **It covers text**: `ToString()` of `ScaleB(1, 1 << 29)` needs a power of
  ten of some 10^8-10^9 bits, and a debugger's watch window calls `ToString()`; `Parse("1e999999999")` checks
  the range before any 5^k.

## 6. The mantissa arithmetic (in FullFloat) and FullInt's word layer

The probe (§8) settles the main point: an operation composed of FullInt's public calls (the full product in
a new array, the bit length, a shift with rounding, the carry check; each call checks its arguments, sign
and normalization again) loses to MPFR 2-6 times below 8 words; the same operation in **one pass over the
words** is level with it or faster.

**The split (decided: F10).** Each operation below is loops of float logic (alignment, sticky bits, the
carry, leading zeros, rounding, the retry when undecided) around a few integer kernels. So the float logic
is FullFloat's internal code, as FullDecimal keeps its decimal arithmetic; FullInt gives the integer kernels
as a small public layer. No speed is lost (the same loops run in either assembly; the probe's fast variant
was built so), nothing float-shaped is frozen in FullInt, the tests sit with the code, the dependency is an
ordinary `>=`.

| Layer | C# | C++ | Frozen |
|---|---|---|---|
| integer word operations, in the FullInt package | a public static class over `Span<ulong>` (working name `FullIntWords`) | a header and a namespace declared stable (today "the API is `FullInt.h`; the others are internal") | the signatures below and the word order (public already as `WordOrder`) |
| mantissa arithmetic, the compact form, rounding | in FullFloat: an internal static class beside the struct; managed loops below a threshold, the word layer above | in FullFloat.Cpp, the same split | nothing public |
| the shell: sign, exponent, special values, precision rules, text, functions | FullFloat | FullFloat | FullFloat's API |

**FullFloat's mantissa operations** (internal; magnitudes only):

| Operation | Note |
|---|---|
| round to p bits | the carry may add 1 to the exponent |
| normalize an integer and round | left shift by the leading zeros, then round: FullInt → FullFloat, `x + n`, `Parse`, the functions' fixed-point results |
| mantissa to integer with a mode | `Floor` / `Ceiling` / `Round` / `Truncate`, to FullInt, `IsInteger` |
| add magnitudes | the second shifted by the exponent difference (an input); a far operand only decides the rounding |
| subtract magnitudes | cancellation: any number of top bits may vanish, the result is normalized left |
| multiply, square | the high half with guard bits, the full product only when the rounding is undecided |
| multiply exact | for the fused multiply-add; the product is in [1, 4), so the addition accepts one operand whose top bit may be clear |
| multiply, divide by a word | `x * 3`, `x / 3` |
| divide | guard bits, the remainder only when undecided (as FullDecimal 11c) |
| square root | takes the parity of the exponent (odd E: 2M in [2, 4)); the weak spot today (§8) |
| compare magnitudes of different lengths; count leading zeros; increment with carry | loops of FullFloat's own |
| can it be rounded | an approximation, its error bound, p, the mode → decided or not (the functions, §7) |

Contract: input and output are mantissas of §3.1; the sign stays in the shell, which turns the mode and the
sign into a mode for the magnitude ("toward −∞" of a negative value is "away from zero" of its magnitude);
inputs beside the mantissas: p, the mode, the exponent difference, the exponent's parity; each returns the
exponent correction and whether the result is exact, rounded down or rounded up (the direction of overflow
and underflow, conversions without double rounding, the fused multiply-add, `Sum` / `Dot`, a public "inexact"
result if one is wanted).

**FullInt's word layer: what exists and what is new** (checked in the code, review round 5). It is not
"thin wrappers" throughout:

| Operation | Inside FullInt today | To do |
|---|---|---|
| `Add` | span kernel; right-aligned, unequal lengths, r of n or n + 1 words, returns the carry, r may alias an operand | a wrapper |
| `Subtract` | span kernel; **returns the sign of a − b and writes \|a − b\|**, not a borrow | a wrapper; the contract stated |
| `ShiftRight` | r may alias a | a wrapper |
| `ShiftLeft` | **needs r of a.Length + shift/64 + 1 words even when no bit leaves the top word, and no aliasing**: normalizing after a cancellation does not fit | a contract of the wrapper's own, or FullFloat's own loop |
| `Multiply` (unequal lengths), `Square` | a span function with r of exactly a.Length + b.Length, scratch rented inside; the short paths and the choice of algorithm sit in the engine, twice | the dispatch factored into one span function: a hot path, an A/B benchmark |
| multiply, divide by one word | the engine's loop; the core's `Div(span, word)` | wrappers |
| `DivRem`, the quotient alone | on spans, with preconditions (the divisor without a leading zero word, a remainder buffer of divisor + 2 words as work room) and a pre-dispatch outside it (\|a\| < \|b\|, one- and two-word divisors) | **refactored**: the pre-dispatch on spans, the work room hidden |
| `SqrtRem` | a span form only up to 64 root words, least significant word first, private; above that a recursion on FullInt objects | **new code** in C# and C++; the contract to expose is the normalized one ("2k words, the top word ≥ β/4, an even shift"), which is exactly FullFloat's |
| `MultiplyHigh` | C++ only, n × n only, allocates per recursion level; its error bound is a separate function that reads tuning state | **a port to C#, n × m, the bound returned by the same call** |
| `RoundAway(mode, negative, half, odd)`, beside `RoundingMode` | four private copies (FullInt and FullDecimal, C# and C++) | made public; all three types use it |

- **The layer is a memory-safety boundary.** The core passes span lengths straight to asm without checks
  (only the shifts validate). Every public entry validates lengths and aliasing, and every native call pins
  and crosses P/Invoke (about 10 ns by the code's own comments). This sets the threshold between managed loops
  and the layer higher than the probe suggests; stage 3's .NET spike measures the layer with validation on.
- The aliasing and result-length rules are defined fresh in the wrappers, not copied from the kernels.
- A fused asm kernel stays possible: if stage 3 shows the managed loops losing at 8-64 words, it enters the
  layer under an integer meaning (a + b·2^s).
- Who else uses the layer: integer users without allocations (the layer ANALYSIS.md and the old target of
  ARCHITECTURE.md planned); C# Newton division (`MultiplyHigh`, as C++); FullDecimal's functions, which
  compute a full product and drop the low bits in many places (an exact floor of a·b / 2^k on the type
  `FullInt`; the count and the gain not measured).
- The square root needs work in FullInt whatever FullFloat does.

## 7. Functions: shared with FullDecimal

FullDecimal's functions already compute in **binary fixed point on FullInt** and turn decimal only at the ends.
FullFloat replaces the ends:

| Block today | In FullFloat |
|---|---|
| `Series/`: `RectSeries`, `BitBurst`, `Chudnovsky` | shared as is |
| `LnCore`, `LnAgm`, `LnNewton`, `SinCosSeries`, `AtanSeries`, `AtanNewton`, π and ln 2 caches | shared; they take and give fixed point |
| `ExpFixed` (reduces by ln 10), `LnFixed` (by 10^K) | the reduction by ln 2 and 2^k instead: simpler |
| `TryRoundInterval` (scales by 10^k) | rounding at a bit: a mask and a comparison ("can it be rounded", §6) |
| exact cases (powers of 10, exact decimals) | fewer: powers of 2, dyadic exponents, perfect squares |

- The shared part becomes linked sources (internal in both assemblies), not a new package (FullDecimal's A18).
  The price: each package has its own cache of constants.
- In C++ FullDecimal's functions sit in one 3500-line file; the shared part must be cut out, with names that do
  not collide when a program links both libraries.
- **This touches FullDecimal's files, so it waits until FullDecimal 0.1-preview is out** (stage 6). In C# it is
  more than a move of files: `LnCore`, `LnAgm`, `LnNewton`, `SinCosSeries`, `AtanSeries`, `AtanNewton` and the
  caches are private members of the struct `FullDecimal`; they go into an internal static class with every call
  site. Only `Series/` is free of FullDecimal's types: FullFloat links `Series/*.cs` and `FullHelper.cs`
  unchanged before that. No new code goes into `FullHelper.cs` before FullDecimal is released (it is compiled
  into FullDecimal).
- `double` in the shared code (`Math.Log`, `Math.Pow` decide term counts): fine for results, which correct
  rounding makes unique; no estimate may change which results are produced or feed a resource-rule exception
  differently per platform. Stage 6 asserts it by a test on two platforms.
- Without the decimal scaling the functions should gain on FullDecimal's ratios to MPFR (0.6-2.0 today), most
  at small sizes. Not measured.

New here: `FusedMultiplyAdd`, `ScaleB`, `ILogB`, `BitIncrement` / `BitDecrement`, `Hypot`; later exactly rounded
`Sum` and `Dot` over spans (one rounding for the whole sum), which science asks for most.

## 8. First measurement (2026-12-27)

A probe in C++ (thrown away): p = 64n bits, half-even, 32 random operand pairs, one core of the Ryzen 7730U
under its usual load, one run. **Composed** (c): from FullInt's public in-place API. **By words** (w): raw words,
FullInt's kernels for the product, one rounding pass. M: MPFR 4. Every result compared with MPFR: 0 mismatches.

ns; the ratio is MPFR / ours, above 1 we are faster:

| bits | `×` c | `×` w | `×` M | M/c | M/w | `+` c | `+` w | `+` M | M/c | M/w |
|---|---|---|---|---|---|---|---|---|---|---|
| 64 | 46 | 8.2 | 12.8 | 0.28 | 1.56 | 55 | 10.0 | 8.6 | 0.16 | 0.85 |
| 128 | 48 | 10.0 | 23.8 | 0.50 | 2.37 | 58 | 12.7 | 10.7 | 0.19 | 0.84 |
| 256 | 69 | 35 | 31 | 0.45 | 0.88 | 61 | 12.2 | 16.2 | 0.27 | 1.33 |
| 512 | 122 | 66 | 70 | 0.58 | 1.06 | 92 | 18.1 | 22.5 | 0.24 | 1.24 |
| 1024 | 210 | 147 | 177 | 0.84 | 1.21 | 102 | 27 | 32 | 0.31 | 1.15 |
| 4096 | 1460 | 1354 | 1374 | 0.94 | 1.01 | 150 | 76 | 85 | 0.56 | 1.12 |
| 16384 | 12.1 µs | 11.6 µs | 10.8 µs | 0.90 | 0.94 | 354 | 268 | 319 | 0.90 | 1.19 |
| 65536 | 73.9 µs | 72.4 µs | 82.0 µs | 1.11 | 1.13 | 1558 | 1023 | 1181 | 0.76 | 1.16 |
| 262144 | 338 µs | 344 µs | 615 µs | 1.82 | 1.79 | 5.7 µs | 4.5 µs | 4.9 µs | 0.86 | 1.09 |

Quotient and root, composed only (MPFR / composed):

| bits | 64 | 128 | 256 | 1024 | 4096 | 16384 | 65536 | 262144 |
|---|---|---|---|---|---|---|---|---|
| `÷` | 0.28 | 0.40 | 0.66 | 0.85 | 1.00 | 0.86 | 0.77 | 1.47 |
| `√` | 0.07 | 0.35 | 0.39 | 0.46 | 0.44 | 0.52 | 0.53 | 0.63 |

What it says:
- the composed way is out: the product below about 1000 bits, the sum at every size (0.31 at 1024 bits,
  0.56-0.90 above). The primitives of §6 are a condition, not an optimization;
- **the square root is the weak spot at every size** (the composed way also pays for the remainder, which guard bits avoid);
- the middle products are behind (0.94 at 256 words, the one row of that range here): there the high half
  may help, "by words" does not use it yet;
- the probe had p = 64n and operands of full length only: the mask and operands of different lengths, the
  point of §3.1, are not measured;
- the lead of "by words" is optimistic: it checks no special values and no exponent range, and the sums are of one sign with
  operands less than 64 bits apart. Subtraction with cancellation is not measured. .NET is not measured.

## 9. Decisions

| # | Question | Status |
|---|---|---|
| F1 | Where the precision lives | **decided:** in the value; explicit `bits` overloads; no global or ambient setting |
| F2 | Special values | **decided:** as `double`: ±0, ±∞, NaN, no exceptions from arithmetic |
| F3 | The default precision | **working value 128 bits**, one public property. Reviewed with stage 3's measurements together with the compact width (F6); fixed before the first public preview. A change moves the hand-written precision expectations, and at 64 bits an `Int128` no longer fits the default |
| F4 | From `double` / `float` | **explicit for now**, with the helpers of §5. **To be reconsidered toward implicit** (the owner leans to it): by stage 4's experiment, before 1.0. Explicit → implicit is cheap in previews; implicit → explicit is a source break for every `x * 0.5` |
| F5 | The mantissa | **decided:** the value's own words (`ulong[]` in C#; the C++ storage measured in stage 3) |
| F6 | The compact width: 128 bits (32-byte struct) or 64 (24 bytes); the C++ storage; whether dropping trailing zero words pays | stage 3. The compact code of stage 1 is written for 128 bits and rewritten if F6 says 64 |
| F7 | The limits of the exponent, weighing the cost of text at the limit | stage 3; working limits in §3.4 |
| F8 | How JSON, the bytes and a round-trip text keep the precision; `Parse(text)` of a long text; a value written under one default and read under another | stage 4 |
| F9 | **Who converts between FullFloat and FullDecimal**, and whether the FullFloat package depends on FullDecimal | **decided 2026-12-28: no dependency either way.** *How exactly* is open, to be thought through by stage 4; the working proposal, unless a better one appears, is neutral parts over FullInt (§5): each type gives and takes `(FullInt unscaled, int scale)`, the program that converts has both packages and writes one line. Given up for now: casts, mixed `x * fullDecimal`, generic `CreateChecked` between the two (a neutral interface in FullInt, FULLDECIMAL_DESIGN Q14, would give the last: additive, later). Stages 1-3 use nothing of it |
| F10 | Where the arithmetic lives | **decided:** the float logic in FullFloat, integer word operations and a public `RoundAway` in FullInt (§6), dependency `>=`, the family's word order most significant first |
| F11 | The precision of integers and constants | **decided 2026-12-28: rule N (§4)**: the larger of the two wins, no flag; what nobody sized has the default. Y and P may be tried later in branches of their own, on stage 4's programs |
| F12 | C++ at once, or later | **decided 2026-12-28: C++ from stage 5**, when the base is settled (principle 6) |
| F13 | **How a precision is given** (the family's Q21: an `int` that may mean an argument or a precision, `Log(x, 2)`, `Round(x, 3)`, `Pow(x, 2)`) | **open, the owner's direction 2027-01-01: a separate `Precision` parameter type** (clearer and safer; the compiler tells it from an argument, the unit is seen: bits or digits). Longer to write, so with it a way not to write it each time is to be designed, as FullDecimal plans: **a default or a scope the `Precision` parameter can take its value from**. That touches F1 (no ambient setting; a scope was rejected in §4 because a result then depends on hidden state): to be weighed again, with FullDecimal's rules for a later setting (its O4). Details, one type for the family or one per package, and whether plain `int bits` stays on the operations without a second integer: before stage 4, together with the FullDecimal session |

## 10. Plan

The order: **the correct core first, the fast paths under it second.**

| Stage | What | Needs | Done when |
|---|---|---|---|
| **0** | This document; the probe (done) | — | **done 2026-12-28**: the architecture and the plan agreed |
| **1** | **The slow, correct core in C#**: the struct in its final layout (`ulong[]`, the compact form), special values, the exponent range, `ResultPrecision`, `+ − × ÷ √`, the fused multiply-add, comparisons, the hash, integers and `double`. Above the compact form only FullInt's public operations (the exact result, then `DivideByPow2` with the mode: the probe's "composed" way); up to 128 bits two words in the struct and a widening product, fast from the start. FullInt and FullDecimal are not touched | 0 | the vectors of stage 2 pass |
| **2** | References: a `gmpy2` vector generator (MPFR 4.2.2 here; it must run on gmpy2 2.1.5 too, the version of FullDecimal's CI), **every vector with explicit precisions**, all modes with the mapping table and the derived `HalfUp` / `HalfDown`, precisions 1 to 10^4 bits, operands of different lengths and precisions, special values, cancellation, the range's boundaries; C# and C++ readers. The layout is FullDecimal's: `FullFloat/tools`, `FullFloat/vectors` | 0 | vectors committed, checked in CI |
| **3** | Spikes, alongside 1 and 2: C++ by words against MPFR (`−` with cancellation, far operands, `÷`, `√`, the mask, operands of different lengths); in .NET the threshold between managed loops and the word layer with validation on (a file in `FullInt.Benchmarks`, which has `InternalsVisibleTo`; thrown away), the compact width, trailing zero words; the C++ storage | 0 | the word layer's signatures fixed; F3, F6, F7 closed |
| **4** | The API settled on the slow core: the overloads and names, conversions (with FullDecimal as F9 decides), text, bytes, JSON; an overload with `bits` for every operation. **The porting experiment** (below); the analyzer for `double` literals (about 200 lines and tests) | 1, 2 | shortest and fixed forms against the generator; F4, F8, F9 closed |
| **5** | The word layer in FullInt, C# and C++ (FullInt's session, preview.4: §6's table); FullFloat's fast mantissa arithmetic on it, put under the core; the C++ class. **The slow core stays in the tests as the reference**: it runs in CI without MPFR | 3, 4 | vectors pass in C# and C++; speed as the probe's "by words" |
| **6** | The shared function sources cut out of FullDecimal (§7); all functions and constants | 5, FullDecimal 0.1-preview released and on the FullInt package | vectors pass; FullDecimal's unchanged |
| **7** | Generic math: `IFloatingPointIeee754` and the function interfaces; `%` and `Ieee754Remainder`; the members listed in appendix A.1 | 6 | FullInt's generic-math test approach passes |
| **8** | Benchmarks against MPFR (C++) and .NET rivals, tuning, packages, 0.1-preview | 5-7 | published |

**Stages 1, 2 and 3 can start**, in parallel; they touch nothing of FullInt or FullDecimal.

**Stage 1's working settings** (the designing session's proposals, taken unless the owner objects; each is
cheap to change before stage 4):

| What | Setting |
|---|---|
| The project | targets `netstandard2.0;net8.0`, namespace `FullNumerics`, the reference to FullInt through `FullIntRoot` as FullDecimal, `OverflowException` for the resource rule, a provisional limit in bits |
| The names and the overloads | `Precision`, `DefaultPrecision`, `BitsForDigits` (ceil(digits · log2 10), in integers), `(a, b)`, `(a, b, mode)`, `(a, b, bits, mode)`; 1 ≤ `bits` ≤ the resource limit |
| The operator matrix | the compile-only test of §5 is written first; the list of operators follows from it |
| The compact path's reach | operands of 1-2 words whose result's precision is ≤ 128 bits; everything else the big path; the test hook |
| Stage 1 without stage 2 | the mode mapping and the first vectors are written with the core, not after it |

**What the slow core must not get wrong** (it is not plainly correct everywhere):
- "the exact result, then `DivideByPow2`" covers `+ − ×` only. `÷` and `√` need the sticky bit from the
  remainder (`DivRem`, `IntegerSqrtRem`). Far operands cannot be added exactly (an exponent difference of 2^30
  is a shift by a billion bits): a clamp with a sticky bit, the very logic where mistakes hide;
- `FullInt.GetBitLength()` is two's-complement (7 for −128): normalizing a signed value by it is off by one at
  −2^k; the magnitude is used. `DivideByPow2` rounds with the sign, so the signed value is passed to it;
- the reference shares the shell with the fast core (sign, range, special values, the precision rules):
  mistakes there are common to both, only the vectors catch them; the precision rules have no MPFR
  counterpart: expectations written by hand, in terms of `DefaultPrecision`;
- the three internal copies of `FullHelper` and `Series/*` (FullInt, FullDecimal, FullFloat) do not collide
  as long as no test assembly is a friend of two of them.

**The porting experiment of stage 4** (it decides F4 and tests rule N against Y and P):
- routines taken from existing public code, chosen by neither party to the question: an ODE stepper, a Gauss
  quadrature, statistics over a `double[]`; at least one keeps its constants as literals, at least one in a
  table; plus a generic `<T>` version of one (with hand-written `One` / `CreateChecked` stand-ins: generic
  math itself comes in stage 7), an accumulator over values sized at 53 bits, and one mixed case (unsized data
  meeting a value sized low);
- each run at a chosen precision below the default (53 and 100 bits), at the default, and above (256);
- **the expected precisions under N, Y and P are written before running**; what is looked for under N is the
  creep below D (how often, how much slower, whether it misleads); if it hurts, Y and P are tried in
  branches of their own on the same programs;
- counted under F4's two variants: the compile errors under explicit, split into pure tax and real catches;
  the right digits under implicit with no edits; what the analyzer flags and what it misses;
- the outcome matrix, fixed now: implicit only if the analyzer catches every harmful case in the routines
  with literals **and** the tax under explicit is above one error in ten lines of ported code; a harmful case
  missed in a table is counted, and decides for explicit only if it is missed in both table routines; in
  every other outcome explicit stays through the previews and the question returns before 1.0.

References are for tests and benchmarks only (MPFR is LGPL): outputs compared, code never read or copied, as
with GMP.

## Appendix: how the decisions were reached

**Superseded where it differs from §1-§10.** In particular: A.1-A.2 speak of primitives "in FullInt" and of a
FullInt as the mantissa (replaced by §6); A.3's table of rule Y and its "from `double`: 53 / 24, chosen"
(rule Y itself is not adopted: §4 is rule N); "variant A" there means the split of F10, not the probe's
composed way; "exact values" (a stored precision of 0) is rule P, not adopted.

### A.1 Review round 1 (2026-12-27)

An independent session read this document against the code. Worked in above: the exponent's range (§3.4, an
off-by-one), the two meanings of a stored precision of 0 (§3.2 against §4), the stage numbers, the sign and
the special values of the C++ class, the form by length, torn reads, the hash, the length of a result, the
text round trip, the modes without an MPFR counterpart, thirteen primitives instead of nine, what is reused
and what is new in FullInt, the gaps of the plan.

Not yet designed (found by the review, no proposal yet):
- `%` and `Ieee754Remainder`: `INumber` requires them; the result is exact, the cost grows with the exponent
  difference (up to 2^31): an algorithm and a resource rule;
- the other members generic math requires: `Atan2Pi` and the `…Pi` functions, `Exp2` / `Exp10`, `RootN`,
  `Lerp`, `ReciprocalEstimate`, `TryWriteExponent…` / `TryWriteSignificand…`; each needs a precision rule;
- a public ternary on the explicit overloads (MPFR's users expect it): stage 4;
- `Parse` of hostile text (`1e999999999`): the range check before any 5^k;
- the caches of constants: two packages, each with its own π and ln 2: a memory bound and the thread rule;
- `double` in the shared function code (`Math.Log`, `Math.Pow` for estimates): fine for results, which correct
  rounding makes unique; an estimate that feeds a resource-rule exception must not depend on the platform.

### A.2 Review round 2 (2026-12-27): where the primitives live, consistency, refactoring

#### 12.1 F10: the review's recommendation, accepted by the owner (variant A)

**Do not put the float logic into FullInt. Give FullInt a small public layer of integer word operations and
keep the mantissa arithmetic in FullFloat, as FullDecimal keeps its decimal arithmetic.**

Why (the decomposition was checked in the code): each of the thirteen primitives of §6 is loops of float
logic (alignment, sticky bits, the carry, leading zeros, rounding, the retry when undecided) around a few
integer kernels (shift, add / subtract on slices, product, square, quotient, root). So:
- no speed is bought by placing them in FullInt: the same loops run in either assembly. The probe's variant B
  (§8) was built exactly so: the logic outside FullInt, FullInt's kernels for the product;
- thirteen new and unproven signatures (p, mode, exponent difference, parity, ternary, correction) would be
  frozen in FullInt and would change as FullFloat grows; each change a FullInt release: the lockstep of §6;
- their tests are float vectors, which are FullFloat's: FullInt would ship code tested elsewhere;
- FullFloat would be the family's special case: FullDecimal has its own arithmetic over FullInt (`Compact96`,
  its `RoundAway`, the guard-bit quotient);
- the second draft's argument against the "small word operations" ("the rounding logic written twice") holds
  for every option: it is written in C# and in C++ in any case.

| Layer | C# | C++ | Frozen |
|---|---|---|---|
| integer word operations, in the FullInt package | a public static class over `Span<ulong>` (working name `FullIntWords`): thin wrappers over what the engine calls already | a header and a namespace declared stable (today "the API is `FullInt.h`; the others are internal and may change") | about 8 classical signatures and the word order |
| mantissa arithmetic (the 13 of §6, the compact form, rounding, the ternary) | in FullFloat: an internal static class beside the struct; managed loops below a threshold, `FullIntWords` above | in FullFloat.Cpp, the same split | nothing public |
| the shell | FullFloat | FullFloat | FullFloat's API |

The public additions to FullInt this means:

| Addition | Inside FullInt today | Who else uses it |
|---|---|---|
| `Add`, `Subtract` (right-aligned, carry out), `ShiftLeft`, `ShiftRight` | the core's kernels | integer users without allocations: the layer ANALYSIS.md and ARCHITECTURE.md's target already plan |
| `Multiply` (the full dispatch), `Square` | the engine's dispatch, to be factored into a span function (a hot path: an A/B benchmark) | the same |
| `DivRem` and the quotient alone, `SqrtRem` | internal | the same |
| `MultiplyHigh` (approximate, with its error bound) | C++ only | C# Newton division, as C++ |
| on the type `FullInt`: the exact floor of a·b / 2^k | no | FullDecimal's functions: about twenty places compute the full product and drop the low bits |
| a public `RoundAway(mode, negative, half, odd)` beside `RoundingMode` | four private copies (FullInt and FullDecimal, C# and C++) | all three types |

- Division and the right shift with a mode exist already (`Divide(a, b, mode)`, `DivideByPow2`): the second
  draft's "integer-meaning methods" are mostly there.
- Versioning: FullFloat → FullInt `>=` the version with the layer, extend-only. No lockstep, no diamond with
  FullDecimal. `[Experimental]` is optional: the contracts are classical.
- A fused asm kernel stays possible: if stage 3 shows the managed loops losing at 8-64 words, it enters the
  word layer under an integer meaning (a + b·2^s).
- C++ storage: with this split the C++ value need not embed a FullInt (which has no public writable access to
  its words anyway): own storage with 2-4 inline words is 32-48 bytes instead of 88, with the same compact
  rule as C#. Stage 3 measures.
- **The word order.** Either split freezes spans with the most significant word first. ARCHITECTURE.md's
  target ("IMpnKernels, little-endian limbs", `FullInteger` a readonly struct) no longer matches what is built
  (five asm cores and C++ are most significant first; FullInt is a sealed class): withdraw it and state "the
  family's word order is most significant first". FULLDECIMAL_DESIGN §5.4 stays true: it says how FullDecimal
  reaches FullInt.

This session's opinion: the review is right. What the owner accepted earlier today ("the arithmetic of
mantissas lives in FullInt") rested on two claims that did not survive the code: that the primitives need
the native core in one call, and that they are FullInt's kernels rather than loops around them.

#### 12.2 Consistency of the three types

Consistent already: readonly struct with a compact form and `_big` as the discriminator (FullDecimal 96 bits,
FullFloat 128); the seven modes; the modular hash by value; the resource rule; the ladder of generic math
(`IBinaryInteger`, `IFloatingPoint`, `IFloatingPointIeee754`); linked shared sources.

Justified by the type: IEEE values and no exceptions (`double` against `decimal`); the precision as a property
in bits against an argument in digits; the text round trip only at the default precision (the one promise of
the family FullFloat cannot keep: so the round-trip format of F8 belongs to the first release).

Accidental, to remove:
- the arithmetic of one type in another's package, and the lockstep: gone with 12.1;
- `RoundAway`: four identical private copies, six with FullFloat: one public helper in FullInt;
- FullDecimal's C++ in one 3500-line file against C# in many: FullFloat's C++ is split per C# file from the
  start; FullDecimal's with stage 6;
- to decide: `MidpointRounding` overloads as FullDecimal has; the default precision as a public property, as
  FullDecimal's `DefaultDigits`; the same exception type for the resource rule; the argument order
  `(…, bits, mode)`; the reference to FullInt through `FullIntRoot`, as FullDecimal.

A trap: `FullHelper.cs` is compiled into FullDecimal; an edit for FullFloat's sake changes FullDecimal's
binary. No new code there before FullDecimal is released.

#### 12.3 Refactoring: what and when

**Nothing in FullInt or FullDecimal has to change for FullFloat to start.**

| Item | Files | When | Risk to released behaviour |
|---|---|---|---|
| F10 decided; the little-endian target withdrawn, the family's word order stated | ARCHITECTURE.md, this document | now | none (documents) |
| the slow core, the vectors, the spikes | new `FullFloat/`; the spike in `FullInt.Benchmarks`; `FullHelper.cs` and `Series/*.cs` linked unchanged | now | none |
| the public word layer | C#: a new file in FullInt.Core, the product dispatch factored out of the engine; C++: a stable header over the internal ones | FullInt preview.4 | low, additive; the dispatch needs an A/B benchmark |
| `MultiplyHigh` in C# | `ShortProduct.cs`, a port of the C++ routine | preview.4 | low: a new path |
| the public `RoundAway` | beside `RoundingMode`, C# and C++ | preview.4 | none |
| FullDecimal on the FullInt package and published | its project file | planned already | FullFloat's package cannot reference an unpublished FullDecimal |
| the function cores cut out of the struct (stage 6) | `FullDecimal.Functions.cs`, `FullDecimal.Trigonometry.cs`, `FullDecimal.cpp` | **after FullDecimal 0.1-preview** | medium: static initialization and inlining may move the speed; the vectors hold the behaviour |
| optional: FullDecimal takes the exact-floor product and the shared `RoundAway`; C# Newton division takes `MultiplyHigh`; `FullDecimal.cpp` split per C# file; the stale sections of ARCHITECTURE.md | — | after the releases, with benchmarks | low to medium |

Not to be touched before FullDecimal 0.1-preview: `FullDecimal.Functions.cs`, `FullDecimal.Trigonometry.cs`,
`FullDecimal.cpp`, `Series/*.cs` (link only), `FullHelper.cs`, the behaviour of `DivideByPow10`,
`DivideByPow2` and `Divide(mode)`.

The order: F10 and the ARCHITECTURE.md target → FullFloat's stages 1-3 with no change elsewhere → FullInt
preview.4 (the word layer, the C# high half, `RoundAway`) → FullFloat's fast paths on that layer → FullDecimal
released and on the package → the cut of the functions and the C++ split → the optional adoptions.

### A.3 Review round 3 (2026-12-27): F3, F4, F11

None of the three blocks stage 1: each sits behind one property, one operator or one function. They are due
before stage 4 (the API settled).

#### 13.1 F3: the default precision

A default is needed: generic math has nowhere to take `bits` from (`T.Parse(s, provider)`, `T.Pi`,
`T.One / T.CreateChecked(3)`).

| Default | For | Against |
|---|---|---|
| 53 | "like `double`"; what MPFR documents as its default | no reason to use the type at its default; `Parse("0.1")` is a `double`'s 0.1 |
| 64 | one word, 19 digits (FullDecimal's `DefaultDigits` is 19); a 24-byte struct | a product of two `long` values is not exact; `Int128` does not fit |
| 113 | the significand of IEEE binary128 | FullFloat is not binary128 anyway; costs as 128 plus a mask; who wants it writes `bits: 113` |
| **128** | two whole words, no mask, 38 digits; the largest size without allocation in .NET; `long`, `Int128` and a product of two `long` exact | twice the digits most need |
| 256 | 77 digits | a product 35 ns against 10 at 128 (§8); in .NET every default operation allocates |

By §8 (C++, variant B) 64 → 128 bits costs about 20 % in `×` and 27 % in `+`; 128 → 256 costs 3.5 times.

**The review's recommendation: the default is the compact width** (F3 and F6 are one decision): 128 if the
compact form stays 128 bits, 64 if it becomes 64. Working value 128. A public property, as FullDecimal's
`DefaultDigits`. After the first public preview a change silently alters `Parse`, `Pi`, `One / 3`.

#### 13.2 F4: from `double` and `float`

The owner's argument is right: every `double`, NaN and ∞ included, is a FullFloat value; nothing is lost,
nothing throws; .NET's guideline allows implicit, and `float` → `double` is implicit. FullDecimal is explicit
for reasons that do not apply here (its cast gives the shortest decimal, not the exact value, and throws for
NaN / ∞). The one argument against is the literal: there is no FullFloat literal, so users write `x * 0.1`.

| Expression (a `double` carries 53 bits) | implicit | explicit |
|---|---|---|
| `x1000 * 0.5` | 1000 bits, correct | does not compile: `x / 2` or a cast |
| `x1000 * 0.1` | 1000 bits, 53 right, not a word in the code | does not compile: `Parse("0.1", 1000)` or a knowing cast |
| `x < 1.5`, `x == 0.0` | compile, exact | need mixed comparison operators |
| `FullFloat y = Math.PI;`, `s += d` over a `double[]` | convenient | a cast each time |

- No ambiguity of overloads if every source type has its own operator: `x * 2` takes `int`, `x * 2.0` `double`.
- "Can be added later": replacing the explicit operator by an implicit one is a binary break, fine in previews.
  After 1.0 the same relief can still be added without a break, as mixed arithmetic operators
  `(FullFloat, double)` (§14). Tightening an implicit conversion later is a source break for every `x * 0.5`
  written: after 1.0 impossible.
- C++ mirrors the choice (an `explicit` constructor from `double` if C# is explicit).

**The review's recommendation (about 65 % sure): explicit in the previews, with precision 53 / 24; mixed
comparison operators with `double` (exact, they remove most of the annoyance); the final decision before
1.0; if implicit then, with a compiler analyzer that flags a non-dyadic `double` literal converted to
FullFloat.**

**Positions (2026-12-27): the owner leans to implicit** (lossless, as the integers and as `float` →
`double`); the designing session leans to explicit at the start (the literal `x * 0.1`). Review round 4
weighs the two once more with both positions stated, and designs the "implicit with an analyzer" variant
concretely.

A side property of "53 bits": arithmetic on converted doubles at 53 bits, half-even, reproduces `double`
arithmetic (outside its overflow and subnormal range).

**FullInt and every integer type → FullFloat: implicit and exact, any length** (about 80 % sure), as
FullDecimal. The default bounds the results of arithmetic, not a conversion. Worked into §4 and §5.

#### 13.3 F11: the precision of integers and constants

**What frames it:** at a precision at or above the default, every rule set below gives the same values and
the same precisions. **The whole question is about computations below the default** (24-127 bits at a default
of 128): "reference results for `double`" is such a use. None of the rule sets cures `x1000 * third` (128
right bits of 1000): that needs an ambient or typed precision, both rejected in §4.

The candidates:

- **P, "exact values" (§4 of the second draft).** A stored precision of 0 = exact; exact with exact stays exact when
  it fits the default. Found by the review: *a cliff*: `x53 * (One / k)` has 53 bits for k a power of two and
  128 for any other k; *only dyadic constants are cured*: `One / 3`, `Pi`, `Sqrt(two)` still raise a 53-bit
  computation to 128; *`Precision` reading 0 is a trap* (`x.WithPrecision(x.Precision + 10)` throws). If P is
  taken: the conversion always exact (any length), `Precision` never 0 and an `IsExact`, the cliff documented.
- **Y, "a precision nobody chose yields to one somebody chose" (the review's proposal).** One flag instead of
  p = 0: the value's precision is *default-origin* or *chosen*. A default-origin value always has a real
  precision.
- **N, no exact values**: integers carry the default. Right only if precision below the default is declared
  out of scope; then all this machinery goes.
- AD, "exact with exact always the default": rejected, it fails the usual `T.One + T.One`.

Y as a table that could replace §4's:

| Operation | Precision of the result | Origin |
|---|---|---|
| chosen with chosen | the larger | chosen |
| chosen with default-origin | that of the chosen one | chosen |
| default-origin with default-origin | the default (the exact result rounded to it) | default-origin |
| `x * 3`, `x + n` (integer overloads); unary `-x`, `Abs`, `ScaleB`, `Sqrt`, `Sin`, … | that of `x` | that of `x` |
| `Add(a, b, bits, mode)`, `x.WithPrecision(bits)`, `Parse(text, bits)` | `bits` | chosen |
| from an integer type, FullInt, `default`, `Zero`, `One` | the exact value, any length; counts as the default | default-origin |
| `Pi`, `E`, `Parse(text)` without bits, from `decimal` / FullDecimal without bits | the default | default-origin |
| from `double` / `float` | 53 / 24 | chosen |
| `x.Precision` | always ≥ 1; `HasDefaultPrecision` beside it | |

On concrete programs (T = FullFloat, default 128):

| Program | P | N | Y |
|---|---|---|---|
| Horner with integer coefficients, x at 1000 bits | 1000 | 1000 | 1000 |
| the same, x at 53 bits | 53 | 128 | 53 |
| Newton's √a from `T.One`, a at 53 | 53 | 128 | 53 |
| `x53 * (T.One + T.One)` | 53 | 128 | 53 |
| `x53 * (T.One / three)`, `x53 * (T.Pi / T.CreateChecked(180))` | 128 | 128 | 53 |
| `x1000 * (T.One / three)` | 1000, 128 right | the same | the same |
| the factorial by `f *= i` | exact, then silently 128: the tag changes | 128 | 128 throughout |

Y: no cliff (the tag never depends on the value); every constant is cured below the default, not the dyadic
ones alone; no p = 0 anywhere. Its price:
- **a computation at the default is cut by a lower chosen precision**: `Parse("2.5") * Pi` (128 bits,
  default-origin) times a value from a `float` (24, chosen) gives 24 bits, where "the larger wins" gives 128.
  A second rule beside "the larger wins";
- it is the reviewer's own construction, no library is known to have exactly this rule (near: a result of
  precision 0 taking the larger of the operands'; exact numbers adopting the precision of the approximate
  operand). Novelty is a risk for the users' understanding;
- bit-exact emulation of `double` in generic code with inexact constants is given by no rule here.

**The review's recommendation: Y (about 60 % sure); if the known shape is preferred, P with the changes
above; N only with precision below the default out of scope.** Either way the rule is one function
(`ResultPrecision(a, b)`), one bit in `_ps` (reserved in §3.2), the same bit in JSON and the bytes.

### A.4 Review round 4 (2026-12-27): F4 once more, both positions

The owner leans to implicit, the designing session to explicit at the start. The review was asked to argue
the owner's side as strongly as it honestly can before judging.

**Its verdict:** for the previews explicit (about 75 % sure), **for a reason of process, not because the
owner's argument is wrong**: it is right on losslessness, on the BCL's precedent and on what the peer
libraries do. For 1.0 the choice is close, near a matter of taste; an experiment in stage 4 can settle it.
The reviewer expects the end to be the owner's shape: implicit in expressions, with an analyzer and decimal
constants.

On real code (x, y, h at a chosen 256 bits):

| Snippet | implicit | explicit |
|---|---|---|
| a Runge-Kutta step: `y + 0.5*h*k1`, `h/6.0 * (k1 + 2.0*k2 + …)` | compiles, all 256 bits right: harmless | 5 errors, fixed by `h/2`, `2*k2`: pure tax |
| tolerances and thresholds: `Abs(err) > 1e-10`, `x < 0.25` | harmless | compile with mixed comparison operators |
| a quadrature with a table: `static readonly double[] w = {0.8888888888888888, …}; sum += w[i] * f(…)` | compiles; 256 bits, **about 16 digits right, silently** | does not compile: stopped at the very place that is wrong |
| `Math.PI * r * r`, `Math.Sqrt(2.0) * x` | 256 bits, **53 right, silently** | does not compile: sent to `FullFloat.Pi(256)` |
| measurements: `foreach (double d in data) sum += d;` | harmless and convenient | a cast per use |
| tests: `x == 0.5`, `Assert.Equal(0.1, x)` | compile; a failure is loud | the first compiles with mixed comparisons |

- By the reviewer's estimate (not a measurement) 70-85 % of `double` literals in formula code are harmless
  (dyadic, integer-valued, tolerances, inputs that are doubles); but almost every ported routine of any size
  has one harmful (π from `Math`, a table, `1.0/3.0`).
- **The costs are not symmetric**: explicit costs seconds, once, visibly; implicit costs nothing until 77
  printed digits have 16 right.
- **Explicit is a partial protection**: the quickest fix of `x * 0.1` is `(FullFloat)0.1`, the same wrong
  value with a cast on it.
- **The peers**: the scientific libraries with operators (the camp FullFloat belongs to) mostly take a
  machine double implicitly and live with the "0.1" entry in their FAQ; the business types are explicit.
  (From the reviewer's memory of public documentation.)
- **The purposes of §1 pull apart**: "reference results for `double`" is served better by implicit (there
  every double is meant as a double), "long computations at hundreds of bits" by explicit.

**Which order can be undone.** Explicit first, relax later: nothing breaks in source, the behaviour does not
change. Implicit first, tighten later: a source break for every `x * 0.5`. And the feedback is asymmetric:
the cost of explicit is loud and gets reported; the cost of implicit is silent, so a preview with implicit
gathers no evidence against itself.

**The analyzer, concretely.** It can ship inside the package (a Roslyn analyzer under `analyzers/dotnet/cs`;
our project files pack extra files already). The rule: a `double` / `float` constant expression converted to
FullFloat whose decimal text is not exactly the double's value: `0.1`, `1.0/3.0`, a `const double`, `Math.PI`
are flagged; `0.5`, `2.0`, `1e3` are not. **It cannot see a non-constant double**: a `static readonly
double[]` table (the worst case above), a local, a value from a file. C# only. About 200 lines and tests.
A real net for the commonest case, with a hole where ported numerical code keeps its constants.

**Found on the way, more important than the choice itself:**
1. **"A double carries 53 chosen bits" (§13.2) has its own silent trap, with a cast or without.**
   `FullFloat sum = 0; foreach (double d in data) sum += d;`: the accumulator yields to the chosen 53 of the
   first double and the whole sum runs at 53 bits, no better than `double`: against "reference results for
   `double`". **The fix: a `double` converts to its exact value with no chosen precision, as an integer
   does** (default-origin under Y, exact under P). Then `0 + d` runs at the default 128, `x24 * 0.5` stays 24,
   `x1000 * d` stays 1000; bit-for-bit `double` arithmetic is had by asking (`Add(a, b, 53)`). It makes the
   owner's "lossless, like the integers" true in the precision rules too. About 70 % sure; it reverses round
   3's agreement with "53". Goes into F11.
2. **C# has a literal for decimal constants already: `0.1m`.** Mixed arithmetic operators with `decimal`
   compute `x * 0.1m` from the exact decimal value, rounded once at x's precision: right at 1000 bits, up to
   28 digits, and a one-key fix for the analyzer to offer. To check in the prototype: no ambiguity of
   overloads. In C++ the same cure is a user-defined literal (`0.1_ff` receives the text).

**The recommendation:**
- previews: an explicit conversion, with mixed comparison operators with `double`, mixed arithmetic with
  `decimal`, a named `FromDouble`; C++: an `explicit` constructor and the `_ff` literal;
- a `double` has no chosen precision, whatever F4 becomes (point 1);
- 1.0: decided by an experiment in stage 4 on the slow core: three real `double` routines (an ODE stepper
  with a coefficient table, a Gauss quadrature with tabulated nodes, statistics over a `double[]`) ported
  under both variants with a compile-time switch; counted: the errors under explicit (tax or a real catch),
  the right digits under implicit without edits, what the analyzer flags and what it misses. If the analyzer
  misses a harmful case in two of three, explicit stays; if it catches all and the tax is large, implicit.

The strongest argument against this recommendation: explicit taxes the harmless majority, does not stop
`(FullFloat)0.1`, and makes the first preview clumsier than its peers; first impressions decide adoption.

### A.5 Review round 5 (2026-12-28): a fresh reviewer on the whole document

A session that took no part in the earlier rounds (rule Y and the split of F10 had been reviewed by nobody
but their author). Worked into §1-§10: the contradiction between "longer than its precision says", "never 0"
and `default(FullFloat)` (§3.1 invariant 2, the precision of a long integer, the one meaning of a stored 0);
rule Y stated as a join, with the operations it left undefined; the accumulator trap and the three other
prices of Y; the real contracts of FullInt's kernels behind the word layer (three of them are new or
refactored code, not wrappers) and the layer as a memory-safety boundary; the two meanings of "variant A";
overflow by the mode; the experiment of stage 4, which as written could not tell Y from P or N and had its
answer for F4 fixed in advance; the checklist before stage 1; text at the exponent's limit; the hash without
a division; the `GetBitLength` trap; the operator matrix. Its verdict on F11: release N, about 65 % sure. The owner changed F11 from Y to N on it, and put C++ at stage 5.

### A.5a Review round 6 (2026-12-28): rule N and F9, a third reviewer

A session that took no part in rounds 1-5. **Rule N: no objection; the right rule to release, about 80 % sure**
(the only candidate that never discards information; its failure is extra bits, where Y's is lost bits; the
rule users of operator wrappers over MPFR know). The strongest argument against: a precision below D is not
sticky, one unsized constant erases it; answered by a fixed-precision wrapper later and a complete set of
`bits` overloads now, not by a flag. Worked into §4 and §5: the integer overload against the conversion for a
long FullInt; the identities; `Min` / `Max` at the larger precision; the decimal conversion said once; the
two readings of "a reference for `double`"; `Epsilon`; the stored precision. On a `double` at 53 or at D: D
stays (at 53, `a*b + c*d` on converted doubles would silently equal the `double` result). The factorial by
`f *= i` stays at 128 bits and is exact through 41!.

F9, the options weighed: (1) FullFloat depends on FullDecimal: casts and mixed operators, but FullFloat
cannot ship before FullDecimal is published, and a break in FullDecimal forces a FullFloat release; (2) the
reverse: touches a package about to be released, money users pull a float; (3) a third package: three
packages, a third version line for forty lines, and conversion operators cannot live in a third assembly, so
it offers no more than (4); (4) neutral parts over FullInt: the recommendation, about 75 % sure; (5) a neutral
interface in FullInt: as (4) plus generic conversion, needs releases of FullInt and FullDecimal, additive,
deferred. (4) → (1) and (4) → (5) are additions; (1) → (4) is a break.

### A.6 What was sent to the reviews

*History: what was sent to review round 3 (its answers: §13).*
- *F3:* let the review weigh the default precision or propose one. Can it be decided later?
- *F4, the owner's question:* integers and FullInt convert implicitly; why not `double` and `float`? A
  `double` converts to FullFloat **without loss** (every `double`, NaN and the infinities included, is a
  FullFloat value), so by .NET's own rule (implicit when nothing is lost and nothing throws) it may be
  implicit, as `float` → `double` is. Or is the type not quite compatible? What FullDecimal does (checked):
  implicit from the integers, FullInt and `decimal`; **explicit from `double` / `float`** (D11) — but there the
  conversion is lossy in meaning (binary to decimal) and NaN / ∞ throw; neither holds for FullFloat. Against
  an implicit conversion stands only the trap of the literal: `x * 0.1` takes a `double` 0.1, right to 17
  digits, into a 1000-bit computation without a word in the code. Also: should FullInt → FullFloat be
  implicit (exact, as FullInt → FullDecimal is), where the draft has it explicit with `bits`?
- *F11:* the owner is not ready to answer; the proposals of §4 stand as working rules and go to the review
  as they are.

*History: what was sent to review round 2 for F10 (decided since: variant A).* The owner's
questions: should the primitives go into FullInt at all, does FullInt itself need them, or do they belong in
FullFloat?

The proposal to review:
- operations with an integer meaning become ordinary methods of the type `FullInt`, useful to FullInt and
  FullDecimal too: the high half of a product (C++ has it), division and square root with a rounding mode,
  a right shift that reports whether anything non-zero was dropped;
- the float logic (add and subtract aligned mantissas with normalization, the exponent correction, the
  exact / down / up result, comparison of fractions of different lengths) is foreign to an integer type: a
  separate static class in the FullInt package (working name `MantissaKernel`) over `Span<ulong>`,
  `[Experimental]`, described as the layer for the family's libraries; C++: a header and a namespace of its
  own. FullInt's own API stays an integer's; FullFloat keeps one object per value above 128 bits; one call
  into the native core per operation. The price: the word order becomes part of that layer.

Rejected, to be challenged by the review:
- in FullFloat, loops in C#: add-with-carry in managed code is several times slower than the asm kernels;
- in FullFloat, a native library of its own: a second copy of the kernels, the builds and the CPU dispatch;
- access to FullInt's internals (`InternalsVisibleTo`): against the project's rule;
- a separate kernel package under all three types: cleaner, but repackages the native library and changes
  the dependencies of the released FullInt.

The review checks in the code how the native core is really called and which of these operations exist
already, and proposes its own split if this one is weak.

Also for round 2 (the owner, 2026-12-27): **the architecture must be consistent across FullInt, FullDecimal
and FullFloat**, and the review checks whether a refactoring of what exists is needed for that: where the
three would differ in layering, naming, the place of shared code, the word order, the dependency and
versioning rules, the C# / C++ mirror, and what must be refactored in FullInt or FullDecimal (and when) so
that FullFloat does not become a special case.
