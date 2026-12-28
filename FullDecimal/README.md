# FullDecimal

Arbitrary-precision decimal numbers for .NET and C++, on top of [FullInt](../README.md). A
`FullDecimal` is an integer mantissa and a decimal scale: `1.50` is 150 with scale 2. There is no
28-digit limit, `0.1 + 0.2 == 0.3` exactly, and the functions (`Sqrt`, `Exp`, `Log`, `Pow`,
trigonometry) are correctly rounded to exactly the digits you ask for.

> **Status: first preview, `0.1.0-preview.1`.** The API may still change before 1.0. The [NuGet
> package](https://www.nuget.org/packages/FullDecimal) and the C++ library (release archives, the vcpkg
> port `fulldecimal`). Tested against Python's `decimal` and `gmpy2` (MPFR); C# and C++ give the same
> digits. [What changed](CHANGELOG.md), [speed](../docs/benchmarks/2026-12-28-fulldecimal-preview1.md),
> [design](../docs/FULLDECIMAL_DESIGN.md).

## C#

```csharp
using FullNumerics;

FullDecimal price = FullDecimal.Parse("19.99");
FullDecimal total = price * 3;                              // 59.97, exact
FullDecimal share = total / 7;                              // 8.567142857142857143 (19 digits by default)
FullDecimal cents = FullDecimal.Round(share, 2);            // 8.57, half to even
FullDecimal third = FullDecimal.Divide(1, 3, 50, RoundingMode.Down);   // 50 digits
FullDecimal e100  = FullDecimal.Exp(1, 100);                // e to 100 digits, correctly rounded
```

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

The same rules and the same digits as C#: C# is the reference, C++ mirrors it.

## Install

| | |
|---|---|
| **.NET** | `dotnet add package FullDecimal --prerelease` (net8.0, netstandard2.0 for .NET Framework 4.6.1+); FullInt comes with it |
| **vcpkg** | the port `fulldecimal` from this repository's registry (as `fullint`: [docs/CPP_INSTALL.md](../docs/CPP_INSTALL.md)) |
| **Ready-built archives** | [GitHub Releases](https://github.com/denis-king/FullNumerics/releases): Windows x64 / x86 (MSVC), Linux x64 / ARM64, macOS Apple Silicon; FullInt's archive beside it, `CMAKE_PREFIX_PATH`, `find_package(FullDecimal)`, `FullDecimal::FullDecimal` |
| **From source** | [FullDecimal.Cpp](FullDecimal.Cpp) with CMake 3.21+, C++20; it builds FullInt from this repository |

## The rules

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

## Speed

Values whose mantissa fits 96 bits live inside the struct, without allocation: on .NET 8 `+ − ×`,
`ToString()` and `Parse` run level with `decimal`, division 1.3× faster. Longer values use FullInt's
assembly kernels and sub-quadratic algorithms.

How many times as fast as the rival (the rival's time / FullDecimal's; above 1 FullDecimal is faster),
C++, one core of an AMD Ryzen 7 7730U, 2026-12-28:

| | 100 digits | 1000 digits | 10,000 digits |
|---|---|---|---|
| `×` against libmpdec (Python's `decimal`) | 5.9× | 13× | 25× |
| division against libmpdec | 1.6× | 7.3× | 31× |
| `Exp`, `Log`, `Pow` against libmpdec | 10-46× | 250-700× | 1200-3000× |
| `Log`, `Log10`, `Pow`, `Atan` against MPFR | 1.7-3.9× | 1.35-3.5× | 0.76-1.5× |
| `Exp`, `Sin` against MPFR | 0.87-1.1× | 1.1× | 1.2-1.7× |

Results equal digit for digit. Behind: `Sqrt` and division against MPFR (0.3-0.75: the decimal
scaling), `Sin` against MPFR below 1000 digits (0.65-0.87), and against libmpdec `ToString` of long
values (0.3-0.7) and `Round` of a long value (libmpdec drops digits; a binary mantissa divides).
All tables, .NET included: [docs/benchmarks/2026-12-28-fulldecimal-preview1.md](https://github.com/denis-king/FullNumerics/blob/master/docs/benchmarks/2026-12-28-fulldecimal-preview1.md).

## Compared with ExtendedNumerics.BigDecimal

Checked against ExtendedNumerics.BigDecimal 3004.0.1.330 on .NET 8:

- **Speed:** at 76 to 4864 digits FullDecimal's `+` is 6-1300×, `×` 10-88× and the division
  75-13,000× faster (FullInt's kernels; BigDecimal computes on `BigInteger`).
- **Precision per call, not per process:** `Divide(a, b, digits)` instead of the static
  `BigDecimal.Precision`, so two libraries in one process do not change each other's results.
- **Correctly rounded functions, exactly the digits asked for:** with `BigDecimal.Precision = 40`,
  its `Arctan(0.7)` is right to 27 digits, and `Exp` / `Ln` return far more digits than asked;
  FullDecimal's `Atan(x, 40)` gives 40 digits, every one correct, in the mode you choose.
- **The scale is kept:** `1.50` stays `1.50` (BigDecimal normalizes it to `1.5`); seven rounding
  modes; `decimal`'s formats and cultures; generic math, JSON and a binary form.

## Correctness

- **References:** golden vectors from Python's `decimal` (libmpdec) and `gmpy2` (MPFR) for every
  operation and rounding mode, in [vectors](vectors) ([tools](tools/README.md) makes them); C# and C++
  read the same files.
- **Functions:** correctly rounded in all seven modes, checked on tens of thousands of random arguments
  against MPFR with extra bits; the exact cases (`Sqrt(x * x)`, `Pow(4, 0.5)`) exact.
- **Text:** every format and culture against `decimal` within its range.
- **Resources:** inputs that would need astronomic work (`Exp(1E+100000000)`) answer at once or
  throw `OverflowException` before allocating.

## Documents

- [docs/FULLDECIMAL_OPERATIONS.md](../docs/FULLDECIMAL_OPERATIONS.md): every operation, its result's
  scale and precision.
- [docs/FULLDECIMAL_DESIGN.md](../docs/FULLDECIMAL_DESIGN.md): the design, the decisions and the
  stages.
- [docs/benchmarks/2026-12-28-fulldecimal-preview1.md](../docs/benchmarks/2026-12-28-fulldecimal-preview1.md):
  speed against `decimal`, libmpdec, MPFR and ExtendedNumerics.
- [CHANGELOG.md](CHANGELOG.md).

## License

MIT, as FullInt.
