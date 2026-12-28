# FullDecimal

Arbitrary-precision decimal numbers for .NET and C++, on top of [FullInt](../README.md). FullDecimal
behaves like `decimal` without its 28-digit limit: `+ − ×` are exact, and division, roots, `Exp`,
`Log`, `Pow` and trigonometry are correctly rounded to exactly the digits you ask for. Long values run
on FullInt's assembly kernels. A `FullDecimal` is an integer mantissa and a decimal scale: `1.50` is
150 with scale 2, so `0.1 + 0.2 == 0.3` exactly.

> **Status: first preview, `0.1.0-preview.1`.** The API may still change before 1.0. Install it from
> the [NuGet package](https://www.nuget.org/packages/FullDecimal) or as the [C++
> library](FullDecimal.Cpp/README.md) (release archives, a vcpkg port, the sources). It is tested
> against Python's `decimal` and `gmpy2` (MPFR) on golden vectors in every rounding mode, and C# and
> C++ give the same digits. [What changed](CHANGELOG.md),
> [speed](../docs/benchmarks/2026-12-28-fulldecimal-preview1.md), [design](../docs/FULLDECIMAL_DESIGN.md).

## What it is for

- Money and accounting beyond `decimal`'s 28 digits, or with the rounding stated in the code.
- Interest, annuity and tax formulas that need `Exp`, `Pow` or `Log` to a stated precision.
- Reference values and test oracles: π, e, `Sqrt(2)` or `Log(10)` to a thousand digits, every digit
  correct.
- Porting code from Python's `decimal` or Java's `BigDecimal`.

It is not a replacement for `double` in numeric code: a decimal value pays for exactness.

## Install

| | |
|---|---|
| **.NET** | `dotnet add package FullDecimal --prerelease` (FullInt comes with it) |
| **C++, vcpkg** | the port `fulldecimal` from this repository's registry ([how](FullDecimal.Cpp/README.md#vcpkg)) |
| **C++, archives** | [GitHub Releases](https://github.com/denis-king/FullNumerics/releases): Windows x64 / x86, Linux x64 / ARM64, macOS Apple Silicon, next to FullInt's archive ([how](FullDecimal.Cpp/README.md#ready-built-the-release-archives)) |
| **C++, sources** | `FetchContent` or `add_subdirectory` of `FullDecimal/FullDecimal.Cpp` ([how](FullDecimal.Cpp/README.md#from-the-sources)) |

## C#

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

## C++

```cpp
#include <fullnumerics/FullDecimal.h>
#include <iostream>

using namespace fullnumerics;

int main()
{
    FullDecimal price = FullDecimal::Parse("19.99");
    FullDecimal total = price * 3;                              // 59.97, exact
    std::cout << Round(total / 7, 2) << "\n";                    // 8.57
    std::cout << Divide(1, 3, 50, RoundingMode::Down) << "\n";   // 0.333… (50 digits)
    std::cout << Pi(30) << "\n";                                 // 3.14159265358979323846264338328
}
```

```cmake
find_package(FullDecimal CONFIG REQUIRED)       # finds FullInt too
target_link_libraries(app PRIVATE FullDecimal::FullDecimal)
```

The same rules and digits as C#: C# is the reference, C++ mirrors it. Text in C++ is the invariant
form only; `decimal`'s format strings and cultures are .NET's. More: [FullDecimal.Cpp/README.md](FullDecimal.Cpp/README.md).

## Why FullDecimal

| | Digits | Functions | Precision | `1.50` stays `1.50` | License |
|---|---|---|---|---|---|
| **FullDecimal** | any (scale up to ±10⁹) | `Sqrt`, `Cbrt`, `RootN`, `Exp`, `Log`, `Log10`, `Log2`, `Pow`; `Sin`, `Cos`, `Tan` and their inverses; the hyperbolic functions and their inverses; π and e; all correctly rounded in 7 modes | per call | yes, and `1.50 == 1.5` | MIT |
| `System.Decimal` | 28-29 | none | fixed | yes | built in |
| `System.Data.SqlTypes.SqlDecimal` | 38 | `Power` only, through `double` | fixed per value | yes | built in |
| ExtendedNumerics.BigDecimal | any | a wide set, trigonometry included; not correctly rounded (measured) | one static setting per process | no by default (a static switch) | MIT |
| libmpdec (Python's `decimal`) | any | `Sqrt`, `Exp`, `Ln`, `Log10`, `Pow`, correctly rounded with half-even only; no trigonometry | per context | yes | BSD, C |
| MPFR | any, binary | all, correctly rounded | per value | (binary) | LGPL, C |
| Java `BigDecimal` | any | `sqrt` and the integer `pow` | per call (`MathContext`) | yes, but `1.50` ≠ `1.5` in `equals` | JVM |

- **Against `decimal`:** no 28-digit limit, no silent rounding of `+ − ×`, and the functions. The
  formats, cultures and trailing zeros stay, and values of up to 28 digits run at about `decimal`'s
  speed on .NET 8.
- **Against ExtendedNumerics.BigDecimal** (measured): the precision is set per call, not once for the
  whole process; the functions are correctly rounded (its `Arctan(0.7)` at `Precision = 40` is right
  to 27 digits); arithmetic is tens to thousands of times faster.
- **Against libmpdec** (measured; the engine of Python's `decimal`): the same digits, and the
  functions correctly rounded in all seven modes, not only half-even. Faster in multiplication,
  division and the functions; slower in `ToString` and `Round` of long values.
- **Against MPFR** (measured; binary): decimal results. Faster in `Log10` and `Atan`, and in `Log`
  and `Pow` from 50 to 1000 digits; behind at 19 digits in `Exp`, `Log`, `Pow` and `Sin`, and in
  `Sqrt` and division.
- Not measured: SqlDecimal and Java's `BigDecimal` (the table gives their documentation), PeterO.Numbers
  (`EDecimal`) and Singulink.Numerics.BigDecimal. For C++ (libmpdec, MPFR, Boost's `cpp_dec_float`,
  Intel's decimal library) see [FullDecimal.Cpp/README.md](FullDecimal.Cpp/README.md#why-use-it).

The figures are in the next section.

## Speed

The cell is how many times as fast FullDecimal is: the rival's time divided by FullDecimal's, so
above 1 FullDecimal is faster and below 1 it is slower (0.5 = twice as slow). One run on .NET 8.0.27,
Windows x64, one core of an AMD Ryzen 7 7730U, 2026-12-28, with 13-17% background load; single cells
vary by 10-15%. libmpdec 4.0.1, ExtendedNumerics.BigDecimal 3004.0.1.330.

Values of up to 28 digits against `decimal`: `+ ×`, `ToString` and `Parse` 0.92-1.12 (level),
division 1.32.

| Long values | 76 digits | 304 | 1216 | 4864 |
|---|---|---|---|---|
| `a * b` against libmpdec | 1.2 | 5.8 | 13 | 50 |
| `Divide(a, b, digits)` against libmpdec | 1.7 | 3.7 | 8.2 | 18 |
| `ToString()` against libmpdec | 1.5 | 1.0 | 0.65 | 0.46 |
| `Round(a, 2)` against libmpdec | 0.24 | 0.23 | 0.16 | 0.05 |
| `a + b` against ExtendedNumerics | 7.2 | 33 | 278 | 1311 |
| `a * b` against ExtendedNumerics | 10 | 35 | 57 | 88 |
| `Divide(a, b, digits)` against ExtendedNumerics | 75 | 444 | 2842 | 13,440 |

| Functions against libmpdec | 19 digits | 100 | 1000 |
|---|---|---|---|
| `Sqrt`, `Exp`, `Log`, `Log10`, `Pow` | 2.5-11 | 5.9-27 | 133-617 |

Against MPFR (C++, the same algorithms; MPFR 4.2.1 on Ubuntu's GMP 6.3.0 with its assembly kernels,
Linux on the same laptop): faster in `Log10` (1.4-3.3) and `Atan` (1.1-1.9) from 19 to 10,000 digits
and in `Log` and `Pow` from 50 to 1000 digits (1.3-1.75); level in `Exp` from 50 digits (0.88-1.16);
behind at 19 digits in `Exp`, `Log` and `Pow` (0.67-0.94), in `Sin` up to 300 digits (0.52-0.82), and
in `Sqrt` and division (0.17-0.74).

Where FullDecimal is behind:
- against `decimal` on .NET 8: comparison, `Round` and the hash of short values (0.63-0.84, 1-5 ns),
  and the chain `a / b * c` (0.77: the quotient carries more digits);
- against `decimal` on .NET Framework 4.8: `+ ×` (0.63), the comparisons (0.43-0.73) and the
  `"N2"` / `"F2"` formats (0.69-0.77); division (2.2×) and `Parse` (1.9×) are faster there;
- against libmpdec: `+` at 304 digits and with different scales at 76 (0.53-0.75), `ToString` of long values
  (0.46-0.65 from 1216 digits; C++ 0.28 at 10,000), `Parse` at 10,000 digits (C++ 0.79) and `Round`
  of a long value (0.05-0.24 when half the digits go, hundreds of times slower when only a few stay:
  libmpdec drops digits, while a binary mantissa divides by a power of ten; with the next FullInt the
  few-digits case takes about 0.2 µs at any length).

C++ on Windows (MSVC, the same machine and day; libmpdec 4.0.1; MPFR 4.2.2 on vcpkg's GMP, generic C
without assembly, which flatters FullDecimal), read the same way:

| | 19 digits | 100 | 1000 | 10,000 |
|---|---|---|---|---|
| `mul` against libmpdec | 1.0 | 5.9 | 13 | 25 |
| `div` against libmpdec | 1.9 | 1.6 | 7.3 | 31 |
| `exp`, `ln`, `pow` against libmpdec | 5.7-21 | 10-46 | 250-700 | 1200-3000 |
| `ln`, `log10`, `pow`, `atan` against MPFR | 0.82-1.8 | 1.7-3.9 | 1.35-3.5 | 0.76-1.5 |
| `exp`, `sin` against MPFR | 0.65-0.96 | 0.87-1.1 | 1.1 | 1.2-1.7 |
| `sqrt`, `div` against MPFR | 0.27-0.35 | 0.31-0.48 | 0.56-0.65 | 0.72-0.75 |

MPFR on a GMP with assembly (Linux in Docker on the same laptop, GCC 13.3, Ubuntu's MPFR 4.2.1 and
GMP 6.3.0), MPFR's time / FullDecimal's:

| MPFR / FullDecimal, Linux | 19 | 50 | 100 | 300 | 1000 | 10000 |
|---|---|---|---|---|---|---|
| mul | 0.98 | 0.72 | **1.17** | **1.01** | 0.92 | **1.01** |
| div | 0.25 | 0.33 | 0.34 | 0.47 | 0.61 | 0.69 |
| sqrt | 0.17 | 0.22 | 0.25 | 0.33 | 0.41 | 0.74 |
| exp | 0.75 | 0.88 | 0.92 | 0.99 | **1.08** | **1.16** |
| ln | 0.67 | **1.44** | **1.59** | **1.75** | **1.57** | 0.73 |
| log10 | **1.55** | **2.75** | **2.97** | **3.32** | **3.08** | **1.43** |
| pow | 0.94 | **1.36** | **1.39** | **1.36** | **1.27** | 0.95 |
| sin | 0.52 | 0.69 | 0.72 | 0.82 | **1.08** | **1.71** |
| atan | **1.09** | **1.91** | **1.90** | **1.42** | **1.17** | **1.08** |

MPFR's time does not include converting its binary result to decimal. All tables:
[docs/benchmarks/2026-12-28-fulldecimal-preview1.md](../docs/benchmarks/2026-12-28-fulldecimal-preview1.md).

## How it works

- **The value** is mantissa × 10^−scale: in C# up to 28 digits inside the struct (no
  allocation), longer a FullInt; in C++ a FullInt (up to 8 words inside the object) and an `int32_t`
  scale.
- **The arithmetic is FullInt's.** `+ −` align the scales by a power of ten, `×` multiplies the
  mantissas and adds the scales, and division and rounding use FullInt's rounded division and its
  powers-of-ten primitives (`DivideByPow10`, `MultiplyByPow10`, `GetDecimalDigitCount`). So products,
  quotients and functions run at the speed of FullInt's binary kernels.
- **A binary mantissa has a price.** Cutting digits (`Round` of a long value) and printing a long
  value divide by a power of ten, where a decimal-word library such as libmpdec just drops words.
- **The functions** are computed in binary fixed point on FullInt (series by binary and rectangular
  splitting, the AGM for logarithms) with a proven error bound, then rounded to decimal digits. When
  the bound straddles a rounding boundary, the computation is repeated with more bits (Ziv's
  strategy), so the result is always correctly rounded.

## What is in it (C#)

C++ has the same operations, without the format strings and cultures.

- **Exact `+`, `-`, `*`.** Nothing is rounded silently; `Add`, `Subtract` and `Multiply(a, b, digits,
  mode)` round when you ask them to.
- **Division** goes to 19 significant digits by default, or more when the quotient has more integer
  digits (it never rounds left of the point). `Divide(a, b, digits, mode)` gives the digits you choose,
  with any `RoundingMode`: `HalfEven` (the default), `HalfUp`, `HalfDown`, `Down`, `Up`, `Floor`,
  `Ceiling`. The `MidpointRounding` overloads are accepted too.
- **Roots and powers.** `Sqrt`, `Cbrt` and `RootN` round the same way, and an exact root is always
  exact (`Sqrt(x * x) == x`). The integer power `Pow(x, n)` is exact for n ≥ 0.
- **Functions.** `Exp`, `Log`, `Log10`, `Log2`, `Log(x, base)`, `Pow(x, y)`, the trigonometric,
  inverse and hyperbolic functions, `Pi(digits)` and `E(digits)` are correctly rounded in every mode,
  and exact where the result is exact (`Pow(4, 0.5m)` is `2`). Without `digits` they give 19 digits.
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

Every operation: [docs/FULLDECIMAL_OPERATIONS.md](../docs/FULLDECIMAL_OPERATIONS.md).

## Coming from `decimal`

- The default precision of division and of the functions is 19 digits, not 28-29: pass `digits` for
  more.
- `+ − ×` never round, so a long chain of multiplications grows: round in loops with
  `Multiply(a, b, digits, mode)`.
- `Round(x, decimals)` gives exactly `decimals` digits after the point and appends zeros
  (`Round(1.5m, 2)` is `1.50`).
- `decimal` literals convert implicitly (`FullDecimal p = 19.99m;`); `double` needs a cast, because it
  is binary, so `Pow(x, 2.5)` does not compile: write `Pow(x, 2.5m)`.
- **A trap:** `Log(x, 50)` is the logarithm to base 50. For 50 digits write
  `Log(x, 50, RoundingMode.HalfEven)`.
- `default(FullDecimal)` is zero. The type is an immutable struct, safe to share between threads,
  and there is no global precision setting to change.
- The limits: the scale goes up to ±(2³⁰ − 64), the functions take up to 500,000,000 digits, and an
  operation that would need more than about 10⁹ digits throws `OverflowException` at once, before it
  allocates.
- Errors: `DivideByZeroException` (also 0 to a negative power), `ArgumentOutOfRangeException`
  (`digits` < 1, `Log` of a value ≤ 0, `Sqrt` of a negative value, a negative value to a fractional
  power), `FormatException` from `Parse`, `OverflowException` for the limits.

## Correctness

- **References.** Golden vectors from Python's `decimal` (libmpdec) and `gmpy2` (MPFR) cover every
  operation and rounding mode; C# and C++ read the same files
  ([vectors](vectors); generated by [tools](tools/README.md)).
- **Functions.** They are correctly rounded in all seven modes, checked on tens of thousands of random
  arguments against MPFR with extra bits; the exact cases (`Sqrt(x * x)`, `Pow(4, 0.5m)`) are exact.
- **Text.** Every format and culture is checked against `decimal` within its range.
- **Resources.** Inputs that would need astronomical work (`Exp(1E+100000000)`) answer at once or
  throw `OverflowException` before allocating.

## Platforms (.NET)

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
`netstandard2.0` (.NET Framework 4.6.2+, Mono, Unity). Trimming and NativeAOT are not verified in
this preview.

C++: Windows x64 / x86, Linux x64 / ARM64 / ARMv7 and macOS on Apple Silicon, all on native kernels
([the table](FullDecimal.Cpp/README.md#installing)).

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
