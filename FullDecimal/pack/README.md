# FullDecimal

Arbitrary-precision decimal numbers for .NET, on top of [FullInt](https://www.nuget.org/packages/FullInt).
FullDecimal behaves like `decimal` without its 28-digit limit: `+ − ×` are exact, and division,
roots, `Exp`, `Log`, `Pow` and trigonometry are correctly rounded to exactly the digits you ask for.
Long values run on FullInt's assembly kernels. A `FullDecimal` is an integer mantissa and a decimal
scale: `1.50` is 150 with scale 2, so `0.1 + 0.2 == 0.3` exactly.

**Status: first preview (0.1.0-preview.1).** The API may still change before 1.0. It is tested
against Python's `decimal` and `gmpy2` (MPFR) on golden vectors in every rounding mode, and a C++
version gives the same digits.

## What it is for

- Money and accounting beyond `decimal`'s 28 digits, or with the rounding stated in the code.
- Interest, annuity and tax formulas that need `Exp`, `Pow` or `Log` to a stated precision.
- Reference values and test oracles: π, e, `Sqrt(2)` or `Log(10)` to a thousand digits, every digit
  correct.
- Porting code from Python's `decimal` or Java's `BigDecimal`.

It is not a replacement for `double` in numeric code: a decimal value pays for exactness.

```csharp
using System.Globalization;
using FullNumerics;

FullDecimal price = 19.99m;                                 // from decimal; or FullDecimal.Parse("19.99")
FullDecimal total = price * 3;                              // 59.97, exact
FullDecimal share = total / 7;                              // 8.567142857142857143 (19 digits by default)
FullDecimal cents = FullDecimal.Round(share, 2);            // 8.57, half to even
Console.WriteLine(cents.ToString("C", new CultureInfo("de-DE")));          // 8,57 €
Console.WriteLine(FullDecimal.Divide(1, 3, 50, RoundingMode.Down));        // 0.333… (50 digits)
Console.WriteLine(FullDecimal.Exp(1, 100));                 // e to 100 digits, correctly rounded
```

## Why FullDecimal

| | Digits | Functions | Precision | `1.50` stays `1.50` | License |
|---|---|---|---|---|---|
| **FullDecimal** | any (scale up to ±10⁹) | `Sqrt`, `Exp`, `Log`, `Pow`, trigonometry, correctly rounded in 7 modes | per call | yes, and `1.50 == 1.5` | MIT |
| `System.Decimal` | 28-29 | none | fixed | yes | built in |
| `System.Data.SqlTypes.SqlDecimal` | 38 | `Power` only, through `double` | fixed per value | yes | built in |
| ExtendedNumerics.BigDecimal | any | not correctly rounded (measured) | one static setting per process | no (`1.5`) | MIT |
| libmpdec (Python's `decimal`) | any | `Sqrt`, `Exp`, `Ln`, `Log10`, `Pow`; no trigonometry | per context | yes | BSD, C |
| MPFR | any, binary | all, correctly rounded | per value | (binary) | LGPL, C |
| Java `BigDecimal` | any | `sqrt` and the integer `pow` | per call (`MathContext`) | yes, but `1.50` ≠ `1.5` in `equals` | JVM |

- **Against `decimal`:** there is no 28-digit limit and no silent rounding of `+ − ×`. Division goes
  to as many digits as you ask, in seven rounding modes, and the functions are there. FullDecimal
  keeps what `decimal` users rely on: the trailing zeros, every format string, `NumberStyles` and
  culture, a struct whose `default` is 0. Values of up to 28 digits (`decimal`'s range) live inside
  the struct without allocation and run at about `decimal`'s speed on .NET 8.
- **Against ExtendedNumerics.BigDecimal** (measured): the precision is an argument of each call, not
  a static setting shared by the whole process. The functions give exactly the digits asked for:
  with `Precision = 40` its `Arctan(0.7)` returns 165 digits, right to 27. FullDecimal is 6-1300×
  faster in `+`, 10-88× in `×` and 75-13,000× in division at 76 to 4864 digits.
- **Against libmpdec** (measured; the C engine of Python's `decimal`): the results are the same,
  digit for digit. On long values multiplication is up to 50× faster (.NET, 4864 digits; C++ 25× at
  10,000) and division up to 31×; the functions are 2.5-21× faster at 19 digits and hundreds to
  thousands of times faster at 1000-10,000 digits. libmpdec is faster in `ToString` of long values
  and in `Round` of a long value.
- **Against MPFR** (measured; binary, the speed reference for correctly rounded functions):
  FullDecimal is level or faster in `Exp`, `Log`, `Log10`, `Pow` and `Atan` at most sizes, with
  decimal results. It is behind in `Sqrt` and division (0.27-0.75) and in `Sin` below 1000 digits
  (0.65-0.87).
- SqlDecimal and Java's `BigDecimal` were not measured; the table gives what their documentation
  states.

## Speed

The cell is how many times as fast FullDecimal is: the rival's time divided by FullDecimal's, so
above 1 FullDecimal is faster and below 1 it is slower (0.5 = twice as slow). One run on one core of
an AMD Ryzen 7 7730U, 2026-12-28, with 13-17% background load; single cells vary by 10-15%. MPFR's
time does not include converting its binary result to decimal.

| | 19 digits | 100 | 1000 | 10,000 |
|---|---|---|---|---|
| `+ ×`, `ToString`, `Parse` against `decimal` (.NET 8) | 0.92-1.12 | | | |
| division against `decimal` (.NET 8) | 1.32 | | | |
| `×` against libmpdec (C++) | 1.0 | 5.9 | 13 | 25 |
| division against libmpdec (C++) | 1.9 | 1.6 | 7.3 | 31 |
| `Exp`, `Log`, `Pow` against libmpdec (C++) | 5.7-21 | 10-46 | 250-700 | 1200-3000 |
| `Log`, `Log10`, `Pow`, `Atan` against MPFR (C++) | 0.82-1.8 | 1.7-3.9 | 1.35-3.5 | 0.76-1.5 |
| `Exp`, `Sin` against MPFR (C++) | 0.65-0.96 | 0.87-1.1 | 1.1 | 1.2-1.7 |

Where FullDecimal is behind:
- against `decimal` on .NET 8: comparison, `Round` and the hash of short values (0.63-0.84, 1-5 ns);
- against `decimal` on .NET Framework 4.8: `+ ×` (0.63), the comparisons (0.43-0.73) and the
  `"N2"` / `"F2"` formats (0.69-0.77); division (2.2×) and `Parse` (1.9×) are faster there;
- against libmpdec: `+` of long values with different scales at 76-304 digits (0.53-0.75),
  `ToString` of long values (0.3-0.7) and `Round` of a long value (libmpdec drops digits, while a
  binary mantissa divides by a power of ten);
- against MPFR: `Sqrt` and division (0.27-0.75, the decimal scaling) and `Sin` below 1000 digits.

The C++ rows run the same algorithms as .NET. All tables, .NET included:
[docs/benchmarks/2026-12-28-fulldecimal-preview1.md](https://github.com/denis-king/FullNumerics/blob/master/docs/benchmarks/2026-12-28-fulldecimal-preview1.md).

## How it works

A value is mantissa × 10^−scale with a binary mantissa. Values of up to 28 digits keep it inside the
struct; longer ones keep a FullInt. The arithmetic is FullInt's, so products, quotients and functions
run on its binary kernels, while cutting digits and printing long values cost a division by a power
of ten. The functions are computed in binary fixed point with a proven error bound and recomputed
with more bits when the bound straddles a rounding boundary, so every result is correctly rounded.
The design: [docs/FULLDECIMAL_DESIGN.md](https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_DESIGN.md).

## What is in it

- **Exact `+ − ×`.** Nothing is rounded silently; `Add`, `Subtract` and `Multiply(a, b, digits,
  mode)` round when you ask them to.
- **Division** goes to 19 significant digits by default, or more when the quotient has more integer
  digits (it never rounds left of the point). `Divide(a, b, digits, mode)` gives the digits you choose,
  with any `RoundingMode`: `HalfEven` (the default), `HalfUp`, `HalfDown`, `Down`, `Up`, `Floor`,
  `Ceiling`. The `MidpointRounding` overloads are accepted too.
- **Roots and powers.** `Sqrt`, `Cbrt` and `RootN` round the same way, and an exact root is always
  exact (`Sqrt(x * x) == x`). The integer power `Pow(x, n)` is exact for n ≥ 0.
- **Functions.** `Exp`, `Log`, `Log10`, `Log2`, `Log(x, base)`, `Pow(x, y)`, the trigonometric,
  inverse and hyperbolic functions, `Pi(digits)` and `E(digits)` are correctly rounded in every mode,
  and exact where the result is exact (`Pow(4, 0.5)` is `2`). Without `digits` they give 19 digits.
- **Rounding and parts.** `Round`, `Truncate`, `Floor`, `Ceiling`, `RoundToPrecision` (significant
  digits), `%` and `DivRem` (the integer quotient).
- **Conversions** from and to every integer type, FullInt, `decimal`, `double` and `float`, correctly
  rounded; from `double` you get the shortest decimal that converts back.
- **Text** works as `decimal`'s does: every standard and custom format, `NumberStyles` and culture,
  for every value. The stable form is `x.ToString(CultureInfo.InvariantCulture)`: `Parse` with the
  same culture gives back the value and the scale.
- **Generic math** on .NET 8 (`INumber<T>`, `IFloatingPoint<T>`), **System.Text.Json** on every target
  (a string of the invariant text, so no digit is lost in JavaScript) and a compact **binary form**
  (`ToByteArray`).
- **Trailing zeros are kept** (`1.50` stays `1.50`), and they compare equal to the shorter form
  (`1.50 == 1.5`, with the same hash).
- There are **no NaN, no infinities and no negative zero**; division by zero throws.

Every operation: [docs/FULLDECIMAL_OPERATIONS.md](https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_OPERATIONS.md).

## Coming from `decimal`

- The default precision of division and of the functions is 19 digits, not 28-29: pass `digits` for
  more.
- `+ − ×` never round, so a long chain of multiplications grows: round in loops with
  `Multiply(a, b, digits, mode)`.
- `Round(x, decimals)` gives exactly `decimals` digits after the point and appends zeros
  (`Round(1.5, 2)` is `1.50`).
- `decimal` literals convert implicitly (`FullDecimal p = 19.99m;`); `double` needs a cast, because it
  is binary. So write `Pow(x, 2.5m)`, not `Pow(x, 2.5)`.
- **A trap:** `Log(x, 50)` is the logarithm to base 50. For 50 digits write
  `Log(x, 50, RoundingMode.HalfEven)`.
- `default(FullDecimal)` is zero. The type is an immutable struct, safe to share between threads,
  and there is no global precision setting to change.
- The limits: the scale goes up to ±(2³⁰ − 64), and an operation that would need more than about
  10⁹ digits throws `OverflowException` at once, before it allocates.

## Platforms

FullDecimal itself is managed code; the arithmetic of long values runs in FullInt:

| Runtime identifier | FullInt's core |
|---|---|
| `win-x64`, `linux-x64` | x86-64 assembly |
| `win-x86` | x86 assembly |
| `linux-arm64` | AArch64 assembly |
| `linux-arm` (ARMv7, 32-bit) | ARMv7 assembly |
| anything else, macOS included | managed C#: the same results, slower |

If the native library cannot be loaded, the managed core takes over silently;
`FULLINT_FORCE_MANAGED=1` forces it. The package has two builds: `net8.0` (with generic math) and
`netstandard2.0` (.NET Framework 4.6.1+, Mono, Unity).

A C++ version with the same rules and digits (release archives, a vcpkg port):
[FullDecimal.Cpp/README.md](https://github.com/denis-king/FullNumerics/blob/master/FullDecimal/FullDecimal.Cpp/README.md).

## Links

- [Source, documentation and benchmarks](https://github.com/denis-king/FullNumerics/tree/master/FullDecimal)
- [Every operation](https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_OPERATIONS.md)
- [The design](https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_DESIGN.md)
- [Every change](https://github.com/denis-king/FullNumerics/blob/master/FullDecimal/CHANGELOG.md)

License: MIT, Copyright (c) 2026 Denys Omelianenko.
