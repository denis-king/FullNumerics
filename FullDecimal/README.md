# FullDecimal

Arbitrary-precision decimal numbers for .NET and C++, on top of [FullInt](../README.md): `decimal`'s
behaviour without its 28-digit limit, exact `+ − ×`, division and functions (`Sqrt`, `Exp`, `Log`,
`Pow`, trigonometry) correctly rounded to exactly the digits you ask for, and FullInt's assembly
kernels underneath. A `FullDecimal` is an integer mantissa and a decimal scale: `1.50` is 150 with
scale 2, so `0.1 + 0.2 == 0.3` exactly.

> **Status: first preview, `0.1.0-preview.1`.** The API may still change before 1.0. The [NuGet
> package](https://www.nuget.org/packages/FullDecimal) and the [C++ library](FullDecimal.Cpp/README.md)
> (release archives, a vcpkg port). Tested against Python's `decimal` and `gmpy2` (MPFR) on golden
> vectors in every rounding mode; C# and C++ give the same digits. [What changed](CHANGELOG.md),
> [speed](../docs/benchmarks/2026-12-28-fulldecimal-preview1.md), [design](../docs/FULLDECIMAL_DESIGN.md).

## C#

```sh
dotnet add package FullDecimal --prerelease
```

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

`net8.0` (with generic math) and `netstandard2.0` (.NET Framework 4.6.1+, Mono, Unity); FullInt comes
with the package and brings native kernels for Windows and Linux on x64, x86, ARM64 and ARMv7, a
managed core elsewhere.

## C++

```cpp
#include <fullnumerics/FullDecimal.h>
#include <iostream>

using namespace fullnumerics;

int main()
{
    FullDecimal price = FullDecimal::Parse("19.99");
    FullDecimal total = price * FullDecimal(3);                        // 59.97
    FullDecimal third = Divide(FullDecimal(1), FullDecimal(3), 50, RoundingMode::Down);
    std::cout << Round(total / FullDecimal(7), 2) << " " << third << " " << Pi(30) << "\n";
}
```

```cmake
find_package(FullDecimal CONFIG REQUIRED)       # brings FullInt
target_link_libraries(app PRIVATE FullDecimal::FullDecimal)
```

From the release archives, the vcpkg port `fulldecimal`, `FetchContent` or `add_subdirectory`; C++20,
MSVC, GCC, Clang: [FullDecimal.Cpp/README.md](FullDecimal.Cpp/README.md). The same rules and digits
as C#: C# is the reference, C++ mirrors it.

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
[docs/benchmarks/2026-12-28-fulldecimal-preview1.md](../docs/benchmarks/2026-12-28-fulldecimal-preview1.md).

## How it works

- **The value** is mantissa × 10^−scale, the mantissa a binary integer. Up to 96 bits it sits inside
  the struct (24 bytes, no allocation: the `decimal`-sized values); longer, it is a FullInt.
- **Arithmetic** is FullInt's: `+ −` align the scales by a power of ten, `×` multiplies the mantissas
  and adds the scales, division and rounding use FullInt's rounded division and its powers-of-ten
  primitives (`DivideByPow10`, `MultiplyByPow10`, `GetDecimalDigitCount`). So products, quotients
  and the functions run at the speed of FullInt's binary kernels.
- **The price of a binary mantissa:** cutting digits (`Round` of a long value) and printing a long
  value divide by a power of ten, where a decimal-word library such as libmpdec just drops words.
- **Functions** are computed in binary fixed point on FullInt (series by binary and rectangular
  splitting, the AGM for logarithms), with a proven error bound, then rounded to decimal digits; when
  the bound straddles a rounding boundary the computation is repeated with more bits (Ziv's strategy),
  so the result is always correctly rounded.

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
  back the value and the scale. Reference: [docs/FULLDECIMAL_OPERATIONS.md](../docs/FULLDECIMAL_OPERATIONS.md).

## Coming from `decimal`

- The default division precision is 19 digits, not 28–29: pass `digits` for more.
- `+ − ×` never round, so a long chain of multiplications grows: round in loops (`Multiply(a, b, digits, mode)`).
- `Round(x, decimals)` gives exactly `decimals` digits after the point, appending zeros
  (`Round(1.5, 2)` is `1.50`).
- `default(FullDecimal)` is zero.

## Correctness

- **References:** golden vectors from Python's `decimal` (libmpdec) and `gmpy2` (MPFR) for every
  operation and rounding mode, in [vectors](vectors) ([tools](tools/README.md) makes them); C# and C++
  read the same files.
- **Functions:** correctly rounded in all seven modes, checked on tens of thousands of random
  arguments against MPFR with extra bits; the exact cases (`Sqrt(x * x)`, `Pow(4, 0.5)`) exact.
- **Text:** every format and culture against `decimal` within its range.
- **Resources:** inputs that would need astronomic work (`Exp(1E+100000000)`) answer at once or throw
  `OverflowException` before allocating.

## Documents

- [docs/FULLDECIMAL_OPERATIONS.md](../docs/FULLDECIMAL_OPERATIONS.md): every operation, its result's
  scale and precision.
- [docs/FULLDECIMAL_DESIGN.md](../docs/FULLDECIMAL_DESIGN.md): the design, the decisions and the
  stages.
- [docs/benchmarks/2026-12-28-fulldecimal-preview1.md](../docs/benchmarks/2026-12-28-fulldecimal-preview1.md):
  speed against `decimal`, libmpdec, MPFR and ExtendedNumerics, all tables.
- [CHANGELOG.md](CHANGELOG.md).

## License

MIT, Copyright (c) 2026 Denys Omelianenko.
