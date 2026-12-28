# FullDecimal for C++

`fullnumerics::FullDecimal` is an arbitrary-precision decimal number for C++20. It is a value type with
the usual operators: `+ − ×` are exact, and division and the functions are correctly rounded to the
digits you ask for. It runs on [FullInt](../../FullInt.Cpp/README.md)'s assembly kernels. It is the C++
mirror of the [.NET library](../README.md), with the same rules and the same digits. MIT license.

> **Status: first preview, `0.1.0-preview.1`.** The API may still change before 1.0.
> [What changed](../CHANGELOG.md), [every operation](../../docs/FULLDECIMAL_OPERATIONS.md) (the C#
> reference; C++ has the same names), [the design](../../docs/FULLDECIMAL_DESIGN.md). To install it
> (archives, vcpkg, FetchContent), see [Installing](#installing).

```cpp
#include <fullnumerics/FullDecimal.h>
#include <iostream>

using namespace fullnumerics;

int main()
{
    FullDecimal a = FullDecimal::Parse("1.50"), b = FullDecimal::Parse("0.25");
    std::cout << a + b << " " << a * b << "\n";              // 1.75 0.3750 (exact, the scale kept)
    std::cout << FullDecimal(1) / 3 << "\n";                 // 0.3333333333333333333 (19 digits)
    std::cout << Divide(2, 3, 5, RoundingMode::Down) << "\n";  // 0.66666
    std::cout << Round(FullDecimal::Parse("2.675"), 2) << "\n";  // 2.68 (decimal: no binary surprise)
    std::cout << Exp(1, 50) << "\n";                         // e to 50 digits, correctly rounded
    std::cout << Pi(30) << "\n";                             // 3.14159265358979323846264338328
    if (FullDecimal::Parse("1.50") == FullDecimal::Parse("1.5")) { /* equal, with the same std::hash */ }
}
```

```cmake
find_package(FullDecimal CONFIG REQUIRED)       # finds FullInt too
target_link_libraries(app PRIVATE FullDecimal::FullDecimal)
```

## What it is for

Money and accounting with more digits than `double` or IEEE decimal types hold, formulas that need
`exp`, `pow` or `log` to a stated precision, reference values and test oracles (π, e or `sqrt(2)` to
a thousand digits, every digit correct), and porting code from Python's `decimal`.

## Why use it

| | Digits | Functions | `1.50` kept | License |
|---|---|---|---|---|
| **FullDecimal** | any (scale up to ±10⁹) | `Sqrt`, `Cbrt`, `RootN`, `Exp`, `Log`, `Log10`, `Log2`, `Pow`; `Sin`, `Cos`, `Tan` and their inverses; the hyperbolic functions and their inverses; π and e; all correctly rounded in 7 modes | yes, and `1.50 == 1.5` | MIT |
| libmpdec (Python's `decimal`) | any | `sqrt`, `exp`, `ln`, `log10`, `pow`, correctly rounded with half-even only; no trigonometry | yes | BSD |
| MPFR | any, binary | all, correctly rounded | (binary) | LGPL |
| Boost.Multiprecision `cpp_dec_float` | fixed at compile time | yes; rounding not guaranteed (documented) | no | Boost |
| Intel Decimal Floating-Point Math Library | 7, 16 or 34 (IEEE 754 decimal) | yes, at those precisions | yes | BSD |

- **Against libmpdec** (measured): the same results, digit for digit. FullDecimal is up to 25× faster
  in multiplication and up to 31× in division; `exp`, `ln` and `pow` are 6-21× faster at 19 digits and
  hundreds to thousands of times faster at 1000-10,000 digits. The functions are correctly rounded in
  all seven rounding modes (libmpdec's only with half-even), and there is trigonometry. libmpdec is
  faster in `ToString` of long values and in `Round` of a long value (hundreds of times when only a few
  digits stay; about 120 ns at any length with the next FullInt).
- **Against MPFR** (measured, on a GMP with assembly): the results are decimal, with no conversion.
  FullDecimal is faster in `log10` (1.4-3.3) and `atan` (1.1-1.9) at every size and in `ln` and `pow`
  from 50 to 1000 digits (1.3-1.75), and level in `exp` from 50 digits. MPFR is ahead at 19 digits in
  `exp`, `ln` and `pow` (0.67-0.94), in `sin` up to 300 digits and in `sqrt` and division
  (0.17-0.74). FullDecimal is MIT-licensed, so a static link into a closed product needs only the MIT
  notice, where LGPL asks for relinking.
- Boost's `cpp_dec_float` and Intel's library were not measured; the table gives what their
  documentation states.
- **Windows and MSVC are first-class**, as for FullInt: CMake, ready-built archives and a vcpkg port.
- **A value type.** Copy, move, `+ − × / %`, `<=>`, `==` (`1.50 == 1.5`), `std::hash` and
  `std::ostream` work; there are no init or clear calls, and no global precision setting.

## What is in it

Everything is in `<fullnumerics/FullDecimal.h>`, under the C# names (free functions where C# has
static methods):
- **Arithmetic.** `+ − ×` are exact. `/` gives 19 significant digits, or more when the quotient has
  more integer digits; `Divide(a, b, digits, mode)` gives the digits you choose. `Add`, `Subtract` and
  `Multiply(a, b, digits, mode)` round. `%` and `Remainder` give the remainder of the integer quotient,
  `DivRem` both. The in-place `Add(r, a, b)`, `Subtract` and `Multiply` reuse the result's storage.
- **Rounding.** `RoundingMode::HalfEven` (the default), `HalfUp`, `HalfDown`, `Down`, `Up`, `Floor`
  and `Ceiling`; `Round(x, decimals, mode)`, `Truncate`, `Floor`, `Ceiling`, `RoundToPrecision`
  (significant digits).
- **Roots and powers.** `Sqrt`, `Cbrt`, `RootN`, `Pow(x, n)` (exact for n ≥ 0) and `Pow(x, y)`.
  `Pow(x, 2.5)` does not compile on purpose: a `double` is binary, so write `FullDecimal::Parse("2.5")`.
- **Functions**, correctly rounded and exact where the result is exact: `Exp`, `Log`, `Log10`, `Log2`,
  `Sin`, `Cos`, `Tan`, `Asin`, `Acos`, `Atan`, `Atan2`, `Sinh`, `Cosh`, `Tanh`, `Asinh`, `Acosh`,
  `Atanh`, and the constants `Pi(digits)` and `E(digits)`. Without `digits` they give 19 digits.
  `Log(x, 50)` is the logarithm to base 50; for 50 digits write `Log(x, 50, RoundingMode::HalfEven)`.
- **Conversions and text.** From every integer type and FullInt; `FromDouble` (the shortest decimal
  that converts back) and `FromDoubleExact`; `static_cast<double>` / `<float>` (correctly rounded) and
  to the integer types. `Parse`, `TryParse` and `ToString` use the invariant form (`"1.50"`,
  `"1.5E+20"`), and `ToBytes` / `FromBytes` a compact binary form. The .NET library adds `decimal`'s
  format strings and cultures.
- **Errors.** There are no NaN, no infinities and no negative zero. Division by zero throws
  `std::domain_error`; bad text `std::invalid_argument`; an argument outside the domain (`Log(0)`,
  `Asin(2)`, an even root of a negative value) or `digits` < 1 `std::out_of_range`; a scale beyond ±(2³⁰ − 64) or an operation that would need more than about
  10⁹ digits `std::overflow_error`, at once and before allocating.

## How it works

- **The value** is mantissa × 10^−scale: a FullInt mantissa (up to 8 words inside the object, with no
  heap allocation) and an `int32_t` scale.
- **The arithmetic is FullInt's.** `+ −` align the scales by a power of ten, `×` multiplies the
  mantissas and adds the scales, and division and rounding use FullInt's rounded division and its
  powers-of-ten primitives (`DivideByPow10`, `MultiplyByPow10`, `GetDecimalDigitCount()`). So products,
  quotients and functions run at the speed of FullInt's binary kernels.
- **A binary mantissa has a price.** Cutting digits (`Round` of a long value) and printing a long
  value divide by a power of ten, where a decimal-word library such as libmpdec just drops words.
- **The functions** are computed in binary fixed point on FullInt (series by binary and rectangular
  splitting, the AGM for logarithms) with a proven error bound, then rounded to decimal digits. When
  the bound straddles a rounding boundary, the computation is repeated with more bits (Ziv's
  strategy), so the result is always correctly rounded.

## Speed

The cell is how many times as fast FullDecimal is: the rival's time divided by FullDecimal's, so
above 1 FullDecimal is faster and below 1 it is slower (0.5 = twice as slow). MSVC, one run on one
core of an AMD Ryzen 7 7730U with 13-17% background load, 2026-12-28; libmpdec 4.0.1, MPFR 4.2.2 on
vcpkg's GMP 6.3.0 (generic C without assembly, which slows MPFR down).
Single cells vary by 10-15%, and MPFR's time does not include converting its binary result to
decimal.

| | 19 digits | 100 | 1000 | 10,000 |
|---|---|---|---|---|
| `mul` against libmpdec | 1.0 | 5.9 | 13 | 25 |
| `div` against libmpdec | 1.9 | 1.6 | 7.3 | 31 |
| `exp`, `ln`, `pow` against libmpdec | 5.7-21 | 10-46 | 250-700 | 1200-3000 |
| `ln`, `log10`, `pow`, `atan` against MPFR | 0.82-1.8 | 1.7-3.9 | 1.35-3.5 | 0.76-1.5 |
| `exp`, `sin` against MPFR | 0.65-0.96 | 0.87-1.1 | 1.1 | 1.2-1.7 |
| `sqrt`, `div` against MPFR | 0.27-0.35 | 0.31-0.48 | 0.56-0.65 | 0.72-0.75 |

MPFR on a GMP with assembly (Linux in Docker on the same laptop and core, GCC 13.3, Ubuntu's MPFR
4.2.1 and GMP 6.3.0) is faster at 19-300 digits: the ratios below are 10-25% lower than on Windows
for the functions and up to 37% for `sqrt` and 33% for division. MPFR's time / FullDecimal's there:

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

Behind libmpdec: `ToString` of long values (level to 0.8 up to 300 digits, 0.28-0.66 from 1000),
`Parse` at 10,000 digits (0.79) and `Round` of a long value (0.002-0.45 at 4 to 10,000 words with
FullInt 1.0.0-preview.3: libmpdec drops digits, a binary mantissa divides by 10^k; when few digits
stay, FullInt's next preview takes about 120 ns at any length instead of up to 16 µs). Every result was
compared with libmpdec's and MPFR's before timing, and the digits were the same. All tables:
[docs/benchmarks/2026-12-28-fulldecimal-preview1.md](../../docs/benchmarks/2026-12-28-fulldecimal-preview1.md).

## Installing

FullDecimal needs FullInt, and every way below brings it or finds it. C++20, CMake 3.21+.

| Platform | Compilers | Archives (built with) |
|---|---|---|
| Windows x64, x86 | MSVC | yes (Visual Studio 2022, `/MD`) |
| Linux x64, ARM64 | GCC, Clang | yes (GCC 11, Ubuntu 22.04) |
| macOS, Apple Silicon | Apple Clang | yes (macOS 11.0 and later) |
| Linux ARMv7 | GCC, Clang | vcpkg and sources |

### Ready-built: the release archives

Every FullDecimal release on [GitHub Releases](https://github.com/denis-king/FullNumerics/releases)
carries `FullDecimal-cpp-<version>-<platform>`: a `.zip` for `windows-x64` and `windows-x86`, a
`.tar.gz` for `linux-x64`, `linux-arm64` and `macos-arm64`. Each holds the headers, the static Release and
Debug libraries and the `find_package` files; `FullDecimal-cpp-<version>-SHA256SUMS.txt` lists their
checksums. FullInt has its own archive: take FullInt
1.0.0-preview.3 for the same platform from
[its release](https://github.com/denis-king/FullNumerics/releases/tag/v1.0.0-preview.3), unpack
both, and point CMake at both folders:

```sh
cmake -S . -B build -DCMAKE_PREFIX_PATH="/path/to/FullInt-cpp-1.0.0-preview.3-linux-x64;/path/to/FullDecimal-cpp-0.1.0-preview.1-linux-x64"
cmake -S . -B build -DCMAKE_PREFIX_PATH="C:/libs/FullInt-cpp-1.0.0-preview.3-windows-x64;C:/libs/FullDecimal-cpp-0.1.0-preview.1-windows-x64"
```

### vcpkg

The port `fulldecimal` lives in this repository's vcpkg registry (the branch `vcpkg-registry`) next
to `fullint`, which it depends on. In a manifest-mode project, `vcpkg.json` names it:

```json
{ "dependencies": [ "fulldecimal" ] }
```

and `vcpkg-configuration.json`, next to it, names the registry:

```json
{
  "default-registry": {
    "kind": "git",
    "repository": "https://github.com/microsoft/vcpkg",
    "baseline": "<the commit of your vcpkg clone>"
  },
  "registries": [
    {
      "kind": "git",
      "repository": "https://github.com/denis-king/FullNumerics",
      "reference": "vcpkg-registry",
      "baseline": "193163c0a9f2b2daf993e45a7c0853f8ae1228b8",
      "packages": [ "fullint", "fulldecimal" ]
    }
  ]
}
```

The two baselines are full 40-character commit hashes: `git -C <vcpkg> rev-parse HEAD` for your vcpkg,
and `git ls-remote https://github.com/denis-king/FullNumerics vcpkg-registry` for this registry
(`193163c…` above is the one with FullDecimal 0.1.0-preview.1).
`vcpkg x-update-baseline` moves both forward later. On Linux x64 install NASM first (`apt install
nasm`); on Windows vcpkg brings it. Then, with the vcpkg toolchain
(`-DCMAKE_TOOLCHAIN_FILE=<vcpkg>/scripts/buildsystems/vcpkg.cmake`), `find_package(FullDecimal CONFIG
REQUIRED)` as above. More on the registry and the triplets: [docs/CPP_INSTALL.md](../../docs/CPP_INSTALL.md#vcpkg).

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

`add_subdirectory(<the repository>/FullDecimal/FullDecimal.Cpp)` works the same way. Both build FullInt
from the same checkout (NASM for x64 / x86 comes with the repository on Windows; `apt install nasm`
on Linux x64). To build against an installed FullInt instead, set `-DFULLDECIMAL_FIND_FULLINT=ON`;
`cmake --install` then installs FullDecimal with its `find_package` files.

| Option | Default | Effect |
|---|---|---|
| `FULLDECIMAL_FIND_FULLINT` | OFF | `find_package(FullInt)` instead of the repository's FullInt.Cpp |
| `FULLDECIMAL_INSTALL` | = `FULLDECIMAL_FIND_FULLINT` | The install rules and the `find_package` files |
| `FULLDECIMAL_BUILD_TESTS` | ON when top level | The tests, the libmpdec benchmark and the vectors harness |
| `FULLDECIMAL_WITH_MPFR` | OFF | The benchmark against MPFR too (needs MPFR and GMP) |

## Correctness

The tests read the same golden vectors as C# (from Python's `decimal` and `gmpy2`, in every rounding
mode; [../vectors](../vectors)) and check the core cases: 763,503 checks, run in CI with GCC and Clang on
Linux and MSVC x64 / x86 on Windows, and before every release. On ARM64 and macOS each release archive
is built and checked by a consumer program. The
functions are also checked on tens of thousands of random arguments against MPFR with extra bits.

## License

MIT, Copyright (c) 2026 Denys Omelianenko.
