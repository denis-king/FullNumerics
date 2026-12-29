# FullInt 1.0.0-preview.4: the plan

The one list of what goes into preview.4. What is done is described in the [CHANGELOG](../CHANGELOG.md);
an item leaves this file when it is there. Ratios are FullInt C++ time / GMP 6.3 time (below 1: FullInt
is faster).

## In preview.4

| Item | Done when |
|---|---|
| A public `RoundAway` next to `RoundingMode` (C#, C++) | one public method, used by FullInt itself |
| C++ operations in place on 2-7 words (the result is an operand) | at most 2-3 cycles over the same operation into another object |
| `IntegerSqrt` at 10⁴-10⁵ digits and at 260-800 bits | not slower than `mpfr_sqrt` at 10⁴-10⁵ digits |
| The remainder of `IntegerSqrtRem` and `DivRem` cheaper | at most 1.15x the operation without it (now 1.45x and 1.37x) |
| A version export in the native libraries, checked at start-up (.NET) | an old library next to a new `FullInt.dll` gives the managed core, not an exception later |
| The Jacobi symbol through the half gcd: the invariant written down; dead code removed | the derivation is in `FullInt.HalfGcd.cs` |
| Workflows: `NuGet/login` pinned by commit, write permission only in the jobs that need it | |

## Gaps to GMP, by the size of the gap

Measured on 2026-12-30 with the new rows of `fullint_bench_api` (Zen 3, `--quick`, a laptop in use:
the order of size, not exact figures).

| Function | Words of the result | Ratio |
|---|---|---|
| `Binomial(2k, k)` | 1-32 / 64-256 | 4-15 / 35-37 |
| `Fibonacci`, `Lucas` | 1-4 / 8-64 / 128-256 | 8-14 / 3-7 / 2-3 |
| `Primorial` | 1-256 | 2-4.6 |
| `DivExact` | 8-256 | 2.2-3.3 |
| `Factorial` | 1-256 | 1.6-3 |
| `RemoveFactor` | 1-32 / 64-256 | 1.6-1.8 / 1.0-1.2 |
| `NextProbablePrime`, `PrevProbablePrime` | 32-64 | 1.6-1.7 (`Prev`) |

Known from [the preview.3 report](benchmarks/2026-12-26-preview3.md): `IsPerfectPower` at 16384 words 4-6,
the remainder by a word on long numbers 1.5-3, GCD / extended GCD / Jacobi / roots at 16-256 words
1.2-1.6, ARM64 1.1-1.8.

## Measured first, then decided (.NET)

ReadyToRun in the package; a `net10.0` target; function pointers instead of `DllImport` on 2-8 words;
`MultiplyNoFlags` in the managed product; bounds checks in the managed loops; small values inside the
object. Each needs a measured gain on a quiet machine.

## Waiting for a decision

- The layer of operations on spans of words for FullFloat: in preview.4 (as API or `[Experimental]`) or in preview.5.
- `FullIntJsonConverter` on `netstandard2.0` (a dependency on `System.Text.Json`), dictionary keys.
- `CreateSaturating` / `CreateTruncating` of NaN: the exception or 0, as in .NET.
- FullDecimal's dependency on FullInt during the previews: the exact version or a minimum.

## Later

Opt-in multithreading (its settings are designed first), several loop shapes per kernel, AVX-512,
.NET kernels on macOS and Windows ARM64.
