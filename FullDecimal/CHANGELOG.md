# FullDecimal changes

The FullDecimal package (NuGet `FullDecimal`, C++ `FullDecimal::FullDecimal`, vcpkg port
`fulldecimal`); its own versions, tags `fulldecimal-v<version>`. FullInt's changes: ../CHANGELOG.md.

## Unreleased

### Fixed

- `Sin`, `Cos` and `Tan` at 3045 to 4226 digits could be one unit off in the last digit when the result
  lay very close to a rounding boundary (Cos near π/2): the error bound of the versine doubling
  overflowed a 64-bit integer and was taken 8 to 128 times too small. C# and C++; found by the audit
  of 2026-12-29 (K1). Random arguments were not affected in practice (about 10^-21 a call).
- The functions threw `OverflowException` ("the rounding could not be decided within the working
  precision limit") on long arguments whose value is close to a short decimal: `Cos(Pi(3000))`,
  `Exp(Log(2, 1800))`, `Log(1 + 1E-1800)`, `RootN(Pow(1.01, 2000, 2000), 2000)`. The working precision
  limit counted only the digits asked for; it now counts the arguments' digits too (audit K2). C# and C++.
- C#: `StripTrailingZeros()` of a long value was quadratic (10^300000: 1.5 s, 10^1000000: 31 s); it now
  strips as the division does (7-17 ms), and so do `Pow`, `Log10` and `Log2`, which call it (audit I13).
- `Pow(x, n, digits)` of a power of ten (`1000`, `10.0`, a mantissa 10^z) built the exact power:
  `Pow(1000, 24154000, 5)` took 4 s, with a mantissa of 10^29 it ran out of memory in C# and took 131 s in
  C++. The result is now built directly, in the same form as before (audit I14). C# and C++.
- `Acos` of a tiny argument built (1 − x)(1 + x) exactly: `Acos(1E-100000000)` took 25 s and 2 GB; it now
  answers in milliseconds (audit I15). C# and C++.

### Tests

- Golden vectors at 1800 to 10000 digits (`vectors/long.txt`, MPFR): the fast paths at their working sizes,
  with hard inputs next to a rounding boundary or a tie; with the bug of K1 put back they fail (audit I16).

## 0.1.0-preview.1

The first preview, C# and C++: the arithmetic, rounding, the text of `decimal`, roots, powers, the
exponential, logarithms and trigonometry correctly rounded, generic math on .NET 8, JSON and a binary form.

- The type: an integer mantissa and a decimal scale (±(2^30 − 64)); values up to 96 bits inside the
  struct, longer ones in FullInt; trailing zeros kept, equality and the hash by value; no NaN,
  infinities or negative zero.
- Exact `+ − ×`; rounded `Add` / `Subtract` / `Multiply(a, b, digits, mode)`.
- Division: the default path (19 significant digits, more for more integer digits, never rounded
  left of the point) and `Divide(a, b, digits, mode)`; exact quotients at the ideal scale.
- `RoundingMode` (from FullInt): `HalfEven`, `HalfUp`, `HalfDown`, `Down`, `Up`, `Floor`, `Ceiling`;
  C# also `MidpointRounding`.
- `Round`, `Truncate`, `Floor`, `Ceiling`, `RoundToPrecision`; `%`, `Remainder`, `DivRem`.
- Roots: `Sqrt`, `Cbrt`, `RootN` (19 digits by default, more for more integer digits; an exact root
  always exact, so `Sqrt(x * x) == x`; exactly `digits` digits by the mode on request); the
  integer power `Pow(x, n)` (exact for n >= 0, by the division rules for n < 0; with digits, an exact
  power far longer than the precision is not built: `Pow(1.695, 24154000, 46)` takes well under a millisecond).
- `Exp`, `Log`, `Log(x, newBase)`, `Log10`, `Log2` and `Pow(x, y)` with a fractional exponent:
  correctly rounded in every mode (19 digits by default); exact cases exact (`Log10(1000) = 3`,
  `Log(8, 4) = 1.5`, `Pow(4, 0.5) = 2`).
- `Sin`, `Cos`, `Tan`, `Asin`, `Acos`, `Atan`, `Atan2`, `Sinh`, `Cosh`, `Tanh`, `Asinh`, `Acosh`,
  `Atanh`, and the constants `Pi(digits)`, `E(digits)`: correctly rounded in every mode.
  π by the Chudnovsky series with binary splitting (10^5 digits in about 70 ms, 10^6 in 0.5 s);
  from a few hundred digits the series are summed by rectangular splitting, `ln` normalized by
  factors 1 + 2^−i (a shift and an add each) instead of square roots, from thousands of digits `exp`
  by binary splitting and from 6000 `ln` by the AGM (C++ on our test machine: `ln` 1.6 to 1.9 times
  as fast as MPFR from 50 to 1000 digits, `exp` and `sin` about as fast at 1000; that MPFR ran on vcpkg's GMP
  without assembly, against a GMP with assembly `ln` is 1.4 to 1.75 times as fast:
  docs/benchmarks/2026-12-28-fulldecimal-preview1.md).
- Extreme arguments answer at once or throw `OverflowException` before taking memory: exponents far
  apart (`Atan2(1E+1000000000, 1)`), exact powers and logarithms of powers of ten, operands at the
  scale limits, conversions far out of an integer type's range; a function's working precision is
  bounded (an unrecognized exact case throws instead of running on).
- `(FullDecimal)double` / `float`: the same digits and scale on .NET 8, .NET Framework and in C++;
  `(Half)x` rounded once; `x == fullInt` by value (`x == null` false); C++ `Pow(x, double)` does not
  compile (it used to truncate the exponent to an int).
- Generic math on .NET 8: `INumber`, `ISignedNumber`, `IFloatingPoint` (constants at 19 digits),
  `CreateChecked` / `CreateSaturating` / `CreateTruncating`; `++` / `--`.
- System.Text.Json: written as a string of the invariant text, read from a string or a
  number, the scale kept; on every target framework (the netstandard2.0 build depends on the
  System.Text.Json package).
- A stable binary form: `ToByteArray` / `TryWriteBytes` / `GetByteCount` and a constructor from bytes
  (C++ `ToBytes` / `FromBytes`): the scale as a zigzag varint, then the mantissa's two's complement
  bytes as `BigInteger.ToByteArray()`.
- Conversions: implicit from the integer types, FullInt and `decimal`; explicit to them; to
  `double` / `float` correctly rounded; from them the shortest round-trip decimal, and
  `FromDoubleExact`.
- Text as `decimal`'s (the rules of .NET 8 and 10 on every target framework): `ToString()` with the
  current culture, the standard formats ("G", "R", "F", "N", "C", "P", "E") and custom formats for
  every value, `Parse` / `TryParse` with `NumberStyles` and cultures (the default style also takes an
  exponent). The stable form is the invariant culture's: plain down to 28 zeros after the point,
  scientific otherwise; `Parse` gives back value and scale. C++: the invariant form.
- A resource limit: a result estimated above 10^9 digits throws before any memory is taken.
- Checked against golden vectors computed with Python's `decimal` (libmpdec), MPFR (gmpy2) and an
  independent integer reference, against `System.Decimal`, and against the correctly rounded parsers
  of .NET and C++; C++ under MSVC (x64, x86), GCC and clang, .NET in 64 and 32 bits.
