# FullDecimal for C++

`fullnumerics::FullDecimal` is an arbitrary-precision decimal number for C++20: a value type with the
usual operators, exact `+ − ×`, division and functions correctly rounded to the digits you ask for,
on [FullInt](../../FullInt.Cpp/README.md)'s assembly kernels. The C++ mirror of the
[.NET library](../README.md): the same rules, the same digits. MIT license.

```cpp
#include <fullnumerics/FullDecimal.h>
#include <iostream>

using namespace fullnumerics;

int main()
{
    FullDecimal a = FullDecimal::Parse("1.50"), b = FullDecimal::Parse("0.25");
    std::cout << a + b << " " << a * b << "\n";                    // 1.75 0.3750 (exact, scale kept)
    std::cout << FullDecimal(1) / FullDecimal(3) << "\n";          // 0.3333333333333333333 (19 digits)
    std::cout << Divide(FullDecimal(2), FullDecimal(3), 5, RoundingMode::Down) << "\n";   // 0.66666
    std::cout << Round(FullDecimal::Parse("2.675"), 2) << "\n";    // 2.68 (decimal: no binary surprise)
    std::cout << Exp(FullDecimal(1), 50) << "\n";                  // e to 50 digits, correctly rounded
    std::cout << Pi(30) << "\n";                                   // 3.14159265358979323846264338328
    if (FullDecimal::Parse("1.50") == FullDecimal::Parse("1.5")) { /* equal, the same std::hash */ }
}
```

```cmake
find_package(FullDecimal CONFIG REQUIRED)       # finds FullInt too
target_link_libraries(app PRIVATE FullDecimal::FullDecimal)
```

## Why use it

- **Against libmpdec** (the decimal library behind Python's `decimal`): the same results digit for
  digit, with multiplication up to 25×, division up to 31× and `Exp` / `Log` / `Pow` 6-21× faster at
  19 digits and hundreds to thousands of times faster at 1000-10,000 digits; correctly rounded
  functions in all seven rounding modes; trigonometry (libmpdec has none).
- **Against MPFR** (binary floating point with correctly rounded functions): decimal results with
  no conversion; level or faster in `exp`, `ln`, `log10`, `pow`, `atan` at most sizes; MIT instead of
  LGPL, so a static link into a closed product needs nothing more.
- **Windows and MSVC first-class**, as FullInt: CMake, ready-built archives, a vcpkg port.
- **A value type.** Copy, move, `+ − × / %`, `<=>`, `==` (`1.50 == 1.5`), `std::hash`, `std::ostream`;
  no init / clear calls.

## What is in it

Everything in `<fullnumerics/FullDecimal.h>`, under the C# names (free functions where C# has static
methods):
- **Arithmetic:** `+ − ×` exact; `/` to 19 significant digits (more when the quotient has more
  integer digits); `Divide(a, b, digits, mode)`; `Add`, `Subtract`, `Multiply(a, b, digits, mode)`;
  `%`, `Remainder`, `DivRem` (the integer quotient).
- **Rounding:** `RoundingMode::HalfEven` (the default), `HalfUp`, `HalfDown`, `Down`, `Up`, `Floor`,
  `Ceiling`; `Round(x, decimals, mode)`, `Truncate`, `Floor`, `Ceiling`, `RoundToPrecision`
  (significant digits).
- **Roots and powers:** `Sqrt`, `Cbrt`, `RootN`, `Pow(x, n)` (exact for n ≥ 0) and `Pow(x, y)`.
- **Functions**, correctly rounded, exact where the result is exact: `Exp`, `Log`, `Log10`, `Log2`,
  `Sin`, `Cos`, `Tan`, `Asin`, `Acos`, `Atan`, `Atan2`, `Sinh`, `Cosh`, `Tanh`, `Asinh`, `Acosh`,
  `Atanh`; the constants `Pi(digits)` and `E(digits)`.
- **Conversions and text:** from every integer type and FullInt; `FromDouble` (the shortest decimal
  that converts back) and `FromDoubleExact`; `static_cast<double>` / `<float>` (correctly rounded) and to the integer types; `Parse` / `TryParse` / `ToString` in the
  invariant form (`"1.50"`, `"1.5E+20"`); a compact binary form (`ToBytes` / `FromBytes`). The .NET
  library adds `decimal`'s format strings and cultures.
- No NaN, no infinities, no negative zero; division by zero throws `std::domain_error`.

## Speed

How many times as fast as the rival (the rival's time / FullDecimal's; above 1 FullDecimal is
faster). MSVC, one core of an AMD Ryzen 7 7730U, 2026-12-28, against libmpdec 4.0.1 and MPFR 4.2.2:

| | 19 digits | 100 | 1000 | 10,000 |
|---|---|---|---|---|
| `mul` against libmpdec | 1.0 | 5.9 | 13 | 25 |
| `div` against libmpdec | 1.9 | 1.6 | 7.3 | 31 |
| `exp`, `ln`, `pow` against libmpdec | 5.7-21 | 10-46 | 250-700 | 1200-3000 |
| `ln`, `log10`, `pow`, `atan` against MPFR | 0.82-1.8 | 1.7-3.9 | 1.35-3.5 | 0.76-1.5 |
| `exp`, `sin` against MPFR | 0.65-0.96 | 0.87-1.1 | 1.1 | 1.2-1.7 |
| `sqrt`, `div` against MPFR | 0.27-0.35 | 0.31-0.48 | 0.56-0.65 | 0.72-0.75 |

Behind libmpdec: `ToString` of long values (0.28-0.66 from 1000 digits) and `Round` of a long value
(libmpdec drops digits; a binary mantissa divides by 10^k). Every result was compared with libmpdec's
and MPFR's before timing: the same digits. All tables:
[docs/benchmarks/2026-12-28-fulldecimal-preview1.md](../../docs/benchmarks/2026-12-28-fulldecimal-preview1.md).

## How it works

- **The value** is mantissa × 10^−scale, the mantissa a binary integer. It is a FullInt (up to 8 words
  inside the object, no heap allocation) and an `int32_t` scale.
- **Arithmetic** is FullInt's: `+ −` align the scales by a power of ten, `×` multiplies the mantissas
  and adds the scales, division and rounding use FullInt's rounded division and its powers-of-ten
  primitives (`DivideByPow10`, `MultiplyByPow10`, `GetDecimalDigitCount()`). So products, quotients
  and the functions run at the speed of FullInt's binary kernels.
- **The price of a binary mantissa:** cutting digits (`Round` of a long value) and printing a long
  value divide by a power of ten, where a decimal-word library such as libmpdec just drops words.
- **Functions** are computed in binary fixed point on FullInt (series by binary and rectangular
  splitting, the AGM for logarithms), with a proven error bound, then rounded to decimal digits; when
  the bound straddles a rounding boundary the computation is repeated with more bits (Ziv's strategy),
  so the result is always correctly rounded.

## Installing

FullDecimal needs FullInt; every way below brings it or finds it. C++20, CMake 3.21+.

| Platform | Compilers |
|---|---|
| Windows x64, x86 | MSVC |
| Linux x64, ARM64 | GCC, Clang |
| macOS, Apple Silicon | Apple Clang |

### Ready-built: the release archives

Every FullDecimal release on [GitHub Releases](https://github.com/denis-king/FullNumerics/releases)
carries `FullDecimal-cpp-<version>-<platform>` (`windows-x64`, `windows-x86`, `linux-x64`,
`linux-arm64`, `macos-arm64`): headers, the Release and Debug libraries, the `find_package` files.
Unpack it next to FullInt's archive of the same platform (FullInt's release) and point CMake at both:

```sh
cmake -S . -B build -DCMAKE_PREFIX_PATH="/path/to/FullInt-cpp-1.0.0-preview.3-linux-x64;/path/to/FullDecimal-cpp-0.1.0-preview.1-linux-x64"
```

### vcpkg

The port `fulldecimal` lives in this repository's vcpkg registry, next to `fullint`, which it
depends on. Name both in the registry entry of `vcpkg-configuration.json` (the full file, the
baselines: [docs/CPP_INSTALL.md](../../docs/CPP_INSTALL.md#vcpkg)):

```json
"packages": [ "fullint", "fulldecimal" ]
```

and `"dependencies": [ "fulldecimal" ]` in `vcpkg.json`; then `find_package(FullDecimal CONFIG REQUIRED)`.

### From the sources

```cmake
include(FetchContent)
FetchContent_Declare(FullDecimal
    GIT_REPOSITORY https://github.com/denis-king/FullNumerics
    GIT_TAG        fulldecimal-v0.1.0-preview.1
    GIT_SHALLOW    TRUE
    SOURCE_SUBDIR  FullDecimal/FullDecimal.Cpp)
FetchContent_MakeAvailable(FullDecimal)
target_link_libraries(app PRIVATE FullDecimal::FullDecimal)
```

or `add_subdirectory(<the repository>/FullDecimal/FullDecimal.Cpp)`: both build FullInt from the same
checkout. To build against an installed FullInt instead: `-DFULLDECIMAL_FIND_FULLINT=ON` (then
`cmake --install` installs FullDecimal with its `find_package` files).

| Option | Default | Effect |
|---|---|---|
| `FULLDECIMAL_FIND_FULLINT` | OFF | `find_package(FullInt)` instead of the repository's FullInt.Cpp |
| `FULLDECIMAL_INSTALL` | = `FULLDECIMAL_FIND_FULLINT` | The install rules and the `find_package` files |
| `FULLDECIMAL_BUILD_TESTS` | ON when top level | The tests, the libmpdec benchmark and the vectors harness |
| `FULLDECIMAL_WITH_MPFR` | OFF | The benchmark against MPFR too (needs MPFR and GMP) |

## Correctness

The tests read the same golden vectors as C# (from Python's `decimal` and `gmpy2`, every rounding
mode; [../vectors](../vectors)): 763,503 checks on Windows, Linux and macOS in CI. The functions are
also checked on tens of thousands of random arguments against MPFR with extra bits.
