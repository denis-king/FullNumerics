# FullDecimal 0.1.0-preview.1: speed against `decimal`, libmpdec, MPFR and ExtendedNumerics

2026-12-28, one run on our laptop: Windows x64, AMD Ryzen 7 7730U (Zen 3), one core (core 8), the
machine not idle (an IDE and other work, 13-17% background load). FullDecimal's code as of `a77f6bc`,
built against FullInt at its tag `v1.0.0-preview.3`, the FullInt the package depends on.

- **.NET:** `FullDecimal/FullDecimal.Benchmarks quick` on .NET 8.0.27 and .NET Framework 4.8 (64-bit):
  every case warmed up twice with pauses, a batch of about 1 ms, 15 interleaved rounds, the minimum.
  Rivals: `System.Decimal`; libmpdec 4.0.1 (the engine of Python's `decimal`, through P/Invoke, results
  into a reused number); ExtendedNumerics.BigDecimal 3004.0.1.330 (on .NET 8; on .NET Framework the
  libmpdec column is absent).
- **C++:** `FullDecimal/FullDecimal.Cpp/bench/fulldecimal_vs_rivals.cpp` (`--digits
  19,50,100,300,1000,10000 --cpu 8`), MSVC, against libmpdec 4.0.1 and MPFR 4.2.2 (GMP 6.3.0 from vcpkg: generic C, no assembly; a run
  on Linux against a GMP with assembly is below).
  MPFR works in binary at ceil(D·log2 10) bits; its conversion to decimal is not timed. Batches of
  about 3 ms, the minimum over 7 rounds, the libraries interleaved.
- **The same results:** before timing, every function result is compared with libmpdec's and MPFR's
  (the same D digits); all equal.

The data: the `2026-12-28-fulldecimal-preview1-*.csv` files next to this one (times in ns; .NET also
the bytes allocated a call, not available on .NET Framework).

**How to read the tables:** a ratio cell is the rival's time divided by FullDecimal's: **above 1
FullDecimal is faster** (bold), below 1 it is slower (0.5 = twice as slow, 0.05 = 20 times). The
"time" tables give FullDecimal's own time per call.

## Summary

- **Short values (up to 28 digits) against `decimal`, .NET 8:** level on `+ − ×`, `ToString()` and
  `Parse` (0.92-1.12), faster on division (1.32) and `"F2"` (1.38); behind by 1-5 ns on comparison,
  equality, `Round` and the hash (0.63-0.84), and on the chain `a / b * c` (0.77: the quotient carries
  more digits). On .NET Framework 4.8 the division (2.17), `Parse` (1.93) and `Round` (1.30) are faster,
  `+ ×`, the comparisons and the `"N2"` / `"F2"` formats slower (0.43-0.77).
- **Long values against libmpdec:** multiplication 1.0-50×, division 1.6-31× faster (C++ and .NET);
  `+` 0.5-2.6 (behind at 76-304 digits when the scales differ). Behind: `ToString`, level or a little
  behind up to 300 digits and 0.28-0.66 from about 1000 (FullInt's binary-to-decimal conversion),
  and `Round` of a long value (0.05-0.24: a binary mantissa divides by 10^k, libmpdec drops digits; much faster with FullInt preview.4, below).
- **Functions against libmpdec:** 2.5-21× faster at 19 digits, 6-46× at 100, 130-700× at 1000, up to
  4300× at 10,000 (C++).
- **Functions against MPFR** (C++), the fastest correctly rounded library and binary, on vcpkg's
  GMP (generic C, no assembly): `log10`
  1.5-3.9× and `atan` 1.2-2.5× faster at every size; `ln` and `pow` faster from 50 to 1000 digits
  (1.4-2.1×), level or behind at 19 and at 10,000 (0.76-1.05); `exp` level to 1.2×; `sin`
  0.65-0.87 up to 300 digits, faster from 1000 (1.1-1.7×); `sqrt` and division behind (0.27-0.75), the cost of the
  decimal scaling; `mul` level (0.94-1.22).
  Against MPFR on a GMP with assembly (Linux, below) 10-25% less at 19-300 digits (`sqrt` and
  division up to 37% and 33%): `log10` and `atan`
  still faster everywhere, `ln` and `pow` from 50 to 1000 digits; at 19 digits MPFR ahead in `exp`,
  `ln` and `pow` (0.67-0.94).
- **Against ExtendedNumerics.BigDecimal** (.NET 8): `+` 6-1300×, `×` 10-88×, division 75-13,000× faster.

## .NET: short values against `decimal`

Values up to 96 bits of mantissa live inside the struct (no allocation, 0 bytes). Ratio = `decimal`'s
time / FullDecimal's, above 1 FullDecimal is faster.

| operation | net8: FullDecimal | `decimal` | ratio | net48: FullDecimal | `decimal` | ratio |
|---|---|---|---|---|---|---|
| a + b | 8.0 ns | 8.5 ns | **1.06** | 23.3 ns | 14.7 ns | 0.63 |
| a * b | 7.6 ns | 7.0 ns | 0.92 | 20.7 ns | 13.3 ns | 0.64 |
| a / b | 29.0 ns | 38.2 ns | **1.32** | 57.4 ns | 124 ns | **2.17** |
| a / b * c | 94.5 ns | 72.6 ns | 0.77 | 273 ns | 270 ns | 0.99 |
| a < c | 8.0 ns | 6.7 ns | 0.84 | 31.5 ns | 13.5 ns | 0.43 |
| 2.50 == 2.5000 | 8.3 ns | 6.5 ns | 0.78 | 30.7 ns | 13.5 ns | 0.44 |
| Compare(p, c) | 8.0 ns | 6.4 ns | 0.80 | 26.6 ns | 19.5 ns | 0.73 |
| Round(p, 2) | 13.1 ns | 8.6 ns | 0.66 | 31.5 ns | 40.8 ns | **1.30** |
| ToString() | 81.4 ns | 85.5 ns | **1.05** | 77.0 ns | 80.0 ns | **1.04** |
| ToString("N2") | 83.0 ns | 79.7 ns | 0.96 | 161 ns | 111 ns | 0.69 |
| ToString("F2") | 59.6 ns | 82.4 ns | **1.38** | 117 ns | 90.7 ns | 0.77 |
| Parse | 62.4 ns | 70.2 ns | **1.12** | 137 ns | 265 ns | **1.93** |
| GetHashCode | 5.1 ns | 3.2 ns | 0.63 | 8.1 ns | 5.4 ns | 0.67 |

## .NET 8: long values against libmpdec and ExtendedNumerics

Operands of 76 to 4864 digits, half of them after the point; the division to the same number of
digits; `Round(a, 2)` therefore cuts half the digits. Ratio = the rival's time / FullDecimal's.

| libmpdec / FullDecimal | 76 | 304 | 1216 | 4864 |
|---|---|---|---|---|
| a + b | **2.63** | 0.74 | **1.40** | **1.89** |
| a + b (scales apart) | 0.53 | 0.75 | **1.31** | **1.39** |
| a * b | **1.20** | **5.76** | **13** | **50** |
| Divide(a, b, same digits) | **1.74** | **3.73** | **8.21** | **18** |
| Round(a, 2) | 0.24 | 0.23 | 0.16 | 0.05 |
| ToString() | **1.52** | **1.01** | 0.65 | 0.46 |

| ExtendedNumerics / FullDecimal | 76 | 304 | 1216 | 4864 |
|---|---|---|---|---|
| a + b | **7.24** | **33** | **278** | **1311** |
| a + b (scales apart) | **5.58** | **18** | **101** | **480** |
| a * b | **10** | **35** | **57** | **88** |
| Divide(a, b, same digits) | **75** | **444** | **2842** | **13440** |
| ToString() | **3.60** | **2.54** | **4.11** | **10** |

| FullDecimal .NET 8, time | 76 | 304 | 1216 | 4864 |
|---|---|---|---|---|
| a + b | 40.8 ns | 49.1 ns | 69.3 ns | 210 ns |
| a + b (scales apart) | 71.7 ns | 95.6 ns | 189 ns | 575 ns |
| a * b | 58.6 ns | 168 ns | 1.40 µs | 13.17 µs |
| Divide(a, b, same digits) | 257 ns | 579 ns | 2.98 µs | 32.42 µs |
| Round(a, 2) | 123 ns | 201 ns | 687 ns | 6.81 µs |
| ToString() | 172 ns | 814 ns | 4.87 µs | 26.95 µs |
| Parse | 643 ns | 2.66 µs | 11.56 µs | 62.74 µs |

With FullInt preview.4 (master, a full run the same evening) `Round(a, 2)` at 4864 digits takes
5.64 µs instead of 6.81; when only a few digits remain (`Round(x, 2)` of a value with a long fraction),
C++ takes about 120 ns at any length instead of up to 16.5 µs (`docs/FULLDECIMAL_DESIGN.md`, §30).

## .NET 8: functions

Each cell: FullDecimal's time, in brackets libmpdec's time / FullDecimal's (above 1 FullDecimal is
faster; libmpdec has no trigonometry). x = 1.2345678901234567890123.

| FullDecimal .NET 8 (libmpdec / FullDecimal) | 19 | 100 | 1000 |
|---|---|---|---|
| Sqrt(x) | 171 ns (**6.77**) | 830 ns (**6.36**) | 3.12 µs (**133**) |
| Exp(x) | 2.22 µs (**2.46**) | 3.91 µs (**5.85**) | 59.20 µs (**204**) |
| Log(x) | 2.36 µs (**6.33**) | 3.59 µs (**18**) | 28.01 µs (**617**) |
| Log10(x) | 2.87 µs (**5.76**) | 4.37 µs (**16**) | 29.62 µs (**587**) |
| Pow(x, 2.5) | 4.41 µs (**11**) | 7.23 µs (**27**) | 85.36 µs (**396**) |
| Sin(0.7) | 3.58 µs | 5.10 µs | 54.44 µs |
| Atan(0.7) | 3.53 µs | 8.98 µs | 104.51 µs |
| Sinh(0.7) | 2.86 µs | 4.60 µs | 61.20 µs |
| Pi | 253 ns | 449 ns | 2.46 µs |

## C++: against libmpdec and MPFR, 19 to 10,000 digits

Ratio = the rival's time / FullDecimal's, above 1 FullDecimal is faster; "—": the rival has no such
operation (libmpdec: no `sin`, `atan`; MPFR: no decimal text). `mul` is exact, `div` and the functions
round to D digits; x = 1.2345678901234567890123, 0.7 for `sin` and `atan`, `pow(x, 2.5)`.

| libmpdec / FullDecimal | 19 | 50 | 100 | 300 | 1000 | 10000 |
|---|---|---|---|---|---|---|
| mul | **1.03** | **2.25** | **5.86** | **7.85** | **13** | **25** |
| div | **1.86** | **1.75** | **1.64** | **4.07** | **7.31** | **31** |
| sqrt | **11** | **7.76** | **11** | **30** | **173** | **755** |
| exp | **5.66** | **11** | **10** | **79** | **252** | **1192** |
| ln | **13** | **24** | **30** | **177** | **700** | **2957** |
| log10 | **13** | **23** | **30** | **157** | **666** | **4305** |
| pow | **21** | **31** | **46** | **155** | **453** | **2067** |
| tostr | **2.84** | 0.80 | 0.93 | 0.99 | 0.66 | 0.28 |
| parse | **1.47** | **1.16** | **1.73** | **2.23** | **2.01** | 0.79 |

| MPFR / FullDecimal | 19 | 50 | 100 | 300 | 1000 | 10000 |
|---|---|---|---|---|---|---|
| mul | **1.18** | **1.05** | **1.22** | **1.10** | 0.94 | **1.00** |
| div | 0.35 | 0.49 | 0.48 | 0.59 | 0.65 | 0.72 |
| sqrt | 0.27 | 0.27 | 0.31 | 0.44 | 0.56 | 0.75 |
| exp | 0.96 | **1.07** | **1.11** | 0.99 | **1.14** | **1.21** |
| ln | 0.82 | **1.64** | **1.94** | **2.06** | **1.85** | 0.76 |
| log10 | **1.82** | **3.17** | **3.94** | **3.80** | **3.52** | **1.51** |
| pow | **1.05** | **1.49** | **1.67** | **1.54** | **1.36** | 0.94 |
| sin | 0.65 | 0.81 | 0.87 | 0.87 | **1.12** | **1.72** |
| atan | **1.30** | **2.34** | **2.47** | **1.70** | **1.35** | **1.18** |

| FullDecimal C++, time | 19 | 50 | 100 | 300 | 1000 | 10000 |
|---|---|---|---|---|---|---|
| mul | 13.7 ns | 21.6 ns | 36.7 ns | 122 ns | 853 ns | 30.42 µs |
| div | 79.8 ns | 165 ns | 241 ns | 483 ns | 2.16 µs | 80.84 µs |
| sqrt | 106 ns | 329 ns | 480 ns | 905 ns | 2.28 µs | 58.43 µs |
| exp | 928 ns | 1.36 µs | 2.09 µs | 7.84 µs | 48.73 µs | 2.34 ms |
| ln | 1.17 µs | 1.42 µs | 1.95 µs | 5.12 µs | 24.71 µs | 2.48 ms |
| log10 | 1.31 µs | 1.66 µs | 2.10 µs | 5.68 µs | 26.55 µs | 2.55 ms |
| pow | 2.16 µs | 2.81 µs | 4.05 µs | 12.12 µs | 75.37 µs | 4.96 ms |
| sin | 1.41 µs | 1.81 µs | 2.62 µs | 8.17 µs | 44.91 µs | 2.81 ms |
| atan | 1.71 µs | 2.92 µs | 4.54 µs | 14.94 µs | 79.89 µs | 3.94 ms |
| tostr | 68.8 ns | 155 ns | 235 ns | 612 ns | 2.83 µs | 65.64 µs |
| parse | 44.4 ns | 142 ns | 193 ns | 419 ns | 1.57 µs | 38.69 µs |

## C++ on Linux: MPFR on a GMP with assembly

The Windows run above links MPFR 4.2.2 and GMP 6.3.0 from vcpkg, built by MSVC from GMP's generic C
code without its assembly kernels, which slows MPFR down. The same benchmark was run again on the
same laptop and core in Docker (Ubuntu 24.04 under WSL2, GCC 13.3, FullInt at `v1.0.0-preview.3`),
against Ubuntu's MPFR 4.2.1 and GMP 6.3.0, which has GMP's assembly kernels; libmpdec 4.0.1 was
built from the same source. The data: `2026-12-28-fulldecimal-preview1-linux-x64-ryzen7730u-cpp-ubuntu-gmp.csv`.
Read as above: MPFR's time / FullDecimal's, above 1 FullDecimal is faster.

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

Against this MPFR the ratios are 10-25% lower at 19-300 digits for the functions, up to 37% for
`sqrt` and 33% for division, and about the same at 10,000. FullDecimal stays faster in `log10` (1.4-3.3) and `atan` (1.1-1.9) at every size and in
`ln` and `pow` from 50 to 1000 digits (1.3-1.75), and is level in `exp` from 50 digits (0.88-1.16).
At 19 digits MPFR is ahead in `exp` (0.75), `ln` (0.67) and `pow` (0.94); `sin` is behind up to 300
digits (0.52-0.82), and `sqrt` and division are behind at every size (0.17-0.74). The READMEs quote
these Linux figures for MPFR.

## Precision of ExtendedNumerics.BigDecimal's functions

The READMEs say that ExtendedNumerics' functions are not correctly rounded. The check (2026-12-28,
ExtendedNumerics.BigDecimal 3004.0.1.330, .NET 8):

```csharp
BigDecimal.Precision = 40;
BigDecimal.Arctan(BigDecimal.Parse("0.7"));   // 0.610725964389208616543758876723231910…, 165 digits
FullDecimal.Atan(FullDecimal.Parse("0.7"), 60);   // 0.610725964389208616543758876490236093818503066128827615842868
```

The two agree to 27 digits after the point (`0.610725964389208616543758876`); BigDecimal's digits
from the 28th on are wrong, although 40 were asked for, and it returns 165 digits. FullDecimal's
digits match MPFR's.

## Notes

- The laptop was not idle; a single cell moves by 10-15% between runs. The .NET ratios come from one
  process, interleaved, and are steadier than the times.
- A short .NET run of a few cases (`quick Round`) shows FullDecimal 3-5 times slower: the JIT has not
  yet moved its code to the optimized tier. Measure with the whole set, as here.
