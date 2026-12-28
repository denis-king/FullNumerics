# FullDecimal

Arbitrary-precision decimal numbers for .NET, on top of [FullInt](https://www.nuget.org/packages/FullInt):
`decimal`'s behaviour without its 28-digit limit, exact `+ − ×`, division and functions (`Sqrt`,
`Exp`, `Log`, `Pow`, trigonometry) correctly rounded to exactly the digits you ask for, and FullInt's
assembly kernels underneath. A `FullDecimal` is an integer mantissa and a decimal scale: `1.50` is 150
with scale 2, so `0.1 + 0.2 == 0.3` exactly.

**Status: first preview.** The API may still change before 1.0. Tested against Python's `decimal`
and `gmpy2` (MPFR) on golden vectors in every rounding mode; a C++ version gives the same digits.

```csharp
using System.Globalization;
using FullNumerics;

FullDecimal price = FullDecimal.Parse("19.99");
FullDecimal total = price * 3;                              // 59.97, exact
FullDecimal share = total / 7;                              // 8.567142857142857143 (19 digits by default)
FullDecimal cents = FullDecimal.Round(share, 2);            // 8.57, half to even
FullDecimal third = FullDecimal.Divide(1, 3, 50, RoundingMode.Down);   // 50 digits
FullDecimal e     = FullDecimal.Exp(1, 100);                // e to 100 digits, correctly rounded
Console.WriteLine(cents.ToString("C", new CultureInfo("de-DE")));      // 8,57 €
```

## Why FullDecimal

- **Against `System.Decimal`:** no 28-digit limit and no silent rounding of `+ − ×`; division to as
  many digits as you ask, in seven rounding modes; `Sqrt`, `Exp`, `Log`, `Pow` and trigonometry,
  which `decimal` does not have. Kept from `decimal`: the trailing zeros (`1.50`), every format string,
  `NumberStyles` and culture, a struct with `default` = 0. Values up to 96 bits of mantissa live inside
  the struct without allocation and run at `decimal`'s speed (below).
- **Against BigDecimal packages** (measured: ExtendedNumerics.BigDecimal): the
  precision is an argument of each call, not a static setting shared by the whole process; the
  functions give exactly the digits asked for, every one correct (its `Arctan(0.7)` at
  `Precision = 40` is right to 27 digits); `1.50` stays `1.50`; `+` 6-1300×, `×` 10-88×, division
  75-13,000× faster at 76 to 4864 digits.
- **Against libmpdec** (the C engine of Python's `decimal`, the usual reference for decimal
  arithmetic): the same results, digit for digit; multiplication up to 50× and division up to 31×
  faster on long values, the functions 2.5-21× faster at 19 digits and hundreds to thousands of times
  at 1000-10,000 digits.
- **Against MPFR** (the binary library of correctly rounded functions, the speed reference): level or
  faster in `Exp`, `Log`, `Log10`, `Pow`, `Atan` at most sizes, with decimal results; behind in `Sqrt`
  and division. MIT license (MPFR is LGPL).

Not a replacement for `double` in numeric code: a decimal value pays for exactness. For money
within 28 digits, `decimal` stays the leaner choice on .NET Framework (below).

## Speed

How many times as fast as the rival (the rival's time / FullDecimal's; above 1 FullDecimal is
faster). Short values: .NET 8 against `decimal`; long values and functions: C++ (the same algorithms
as .NET), one core of an AMD Ryzen 7 7730U, 2026-12-28.

| | 19 digits | 100 | 1000 | 10,000 |
|---|---|---|---|---|
| `+ ×`, `ToString`, `Parse` against `decimal` (.NET 8) | 0.92-1.12 | | | |
| division against `decimal` (.NET 8) | 1.32 | | | |
| `×` against libmpdec | 1.0 | 5.9 | 13 | 25 |
| division against libmpdec | 1.9 | 1.6 | 7.3 | 31 |
| `Exp`, `Log`, `Pow` against libmpdec | 5.7-21 | 10-46 | 250-700 | 1200-3000 |
| `Log`, `Log10`, `Pow`, `Atan` against MPFR | 0.82-1.8 | 1.7-3.9 | 1.35-3.5 | 0.76-1.5 |
| `Exp`, `Sin` against MPFR | 0.65-0.96 | 0.87-1.1 | 1.1 | 1.2-1.7 |

Behind: comparison, `Round` and the hash of short values against `decimal` (1-5 ns, 0.63-0.84; on
.NET Framework 4.8 also `+ ×`, 0.63); `Sqrt` and division against MPFR (0.27-0.75: the decimal
scaling); against libmpdec `ToString` of long values (0.3-0.7) and `Round` of a long value (libmpdec
drops digits; a binary mantissa divides). All tables, .NET included:
https://github.com/denis-king/FullNumerics/blob/master/docs/benchmarks/2026-12-28-fulldecimal-preview1.md

## How it works

A value is mantissa × 10^−scale with a binary mantissa: up to 96 bits inside the struct (no
allocation), longer a FullInt. The arithmetic is FullInt's, so products, quotients and functions run
on its binary kernels; cutting digits and printing long values cost a division by a power of ten.
The functions are computed in binary fixed point with a proven error bound and recomputed with more
bits when the bound straddles a rounding boundary, so every result is correctly rounded. Design:
https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_DESIGN.md

## What is in it

- **Exact `+ − ×`.** No silent rounding; `Add`, `Subtract` and `Multiply(a, b, digits, mode)` round
  when you ask them to.
- **Division** to 19 significant digits by default (more when the quotient has more integer digits:
  it never rounds left of the point), or to the digits you give, with any `RoundingMode`: `HalfEven`
  (the default), `HalfUp`, `HalfDown`, `Down`, `Up`, `Floor`, `Ceiling`.
- **Roots** `Sqrt`, `Cbrt`, `RootN` the same way (an exact root is always exact: `Sqrt(x * x) == x`)
  and the integer power `Pow(x, n)` (exact for n ≥ 0).
- **`Exp`, `Log`, `Log10`, `Log2`, `Log(x, base)`, `Pow(x, y)`** correctly rounded in every mode, exact
  where the result is exact (`Pow(4, 0.5)` is `2`); trigonometry, the inverse and hyperbolic
  functions, `Pi(digits)` and `E(digits)` the same way.
- **Generic math** on .NET 8 (`INumber<T>`, `IFloatingPoint<T>`); **System.Text.Json** on every target (a
  string of the invariant text: no digit lost in JavaScript) and a compact **binary form** (`ToByteArray`).
- **Trailing zeros are kept** (`1.50` stays `1.50`) and compare equal to the shorter form
  (`1.50 == 1.5`, the same hash).
- **No NaN, no infinities, no negative zero.** Division by zero throws.
- `Round`, `Truncate`, `Floor`, `Ceiling`, `RoundToPrecision` (significant digits), `%` and `DivRem`
  (the integer quotient), conversions from and to every integer type, FullInt, `decimal`, `double`
  and `float` (correctly rounded; from `double` the shortest decimal that converts back).
- Text as `decimal`'s: every standard and custom format, `NumberStyles`, cultures, for every value.
  The stable form is `x.ToString(CultureInfo.InvariantCulture)`: `Parse` with the same culture gives
  back the value and the scale. Reference: [docs/FULLDECIMAL_OPERATIONS.md](https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_OPERATIONS.md).

## Coming from `decimal`

- The default division precision is 19 digits, not 28–29: pass `digits` for more.
- `+ − ×` never round, so a long chain of multiplications grows: round in loops (`Multiply(a, b, digits, mode)`).
- `Round(x, decimals)` gives exactly `decimals` digits after the point, appending zeros
  (`Round(1.5, 2)` is `1.50`).
- `default(FullDecimal)` is zero.

## Platforms

FullDecimal itself is managed code; the arithmetic of long values runs in FullInt, which brings
native assembly kernels for `win-x64`, `linux-x64`, `win-x86`, `linux-arm64` and `linux-arm`, and a
managed core everywhere else (the same results, slower). Two builds: `net8.0` (with generic math) and
`netstandard2.0` (.NET Framework 4.6.1+, Mono, Unity). The C++ library (release archives, a vcpkg
port): https://github.com/denis-king/FullNumerics/blob/master/FullDecimal/README.md

Source, documentation and benchmarks: <https://github.com/denis-king/FullNumerics>. The operations:
https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_OPERATIONS.md; the design: https://github.com/denis-king/FullNumerics/blob/master/docs/FULLDECIMAL_DESIGN.md; every change:
https://github.com/denis-king/FullNumerics/blob/master/FullDecimal/CHANGELOG.md

License: MIT, Copyright (c) 2026 Denys Omelianenko.
