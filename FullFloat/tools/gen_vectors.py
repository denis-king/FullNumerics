#!/usr/bin/env python3
"""FullFloat golden vectors (docs/FULLFLOAT_DESIGN.md §10, stage 2).

References: MPFR through gmpy2, for outputs only (its code is never read or copied).
Writes FullFloat/vectors/<op>.txt for add, sub, mul, div, sqrt, fma.

A line:   <mode> <bits> <operand> ... = <result>
  mode     FullInt's RoundingMode: HalfEven HalfUp HalfDown Down Up Floor Ceiling
  bits     the precision of the result (always explicit)
  operand  <precision>:<value>     the precision the operand carries
  value    nan | inf | -inf | 0 | -0 | <m>:<e>    the number m * 2^e, m a signed decimal integer

The modes against MPFR (FullInt's names; the same word means different things):
  HalfEven = MPFR_RNDN     Down    = MPFR_RNDZ (toward zero)     Up = MPFR_RNDA (away from zero)
  Floor    = MPFR_RNDD     Ceiling = MPFR_RNDU
  HalfUp, HalfDown: no MPFR counterpart. Derived: the result at bits + 1 toward zero with its
  ternary value; a tie is "exact at bits + 1 with the last bit set" and goes away from zero
  (HalfUp) or toward zero (HalfDown); anything else is MPFR_RNDN's result. Below the smallest
  number the one tie is "exactly half the smallest number" (found in integers): HalfUp gives the
  smallest number, HalfDown zero.

The exponent range is FullFloat's working one (design §3.4): -2^30 <= E <= 2^30 - 2 with the
value in [2^E, 2^(E+1)), which is MPFR's emin = 1 - 2^30, emax = 2^30 - 1 (MPFR's exponent is E + 1).

+, -, * and the fused multiply-add in the ordinary range are also checked against a plain integer
reference in this file.

  gen_vectors.py [names]            writes the files (all, or the named ones)
  gen_vectors.py --check [names]    regenerates in memory and compares with the committed files
                                    (the vector lines; the header names the versions and is not compared);
                                    exit code 1 on any difference
"""
import argparse
import os
import random
import sys

import gmpy2
from gmpy2 import mpfr, mpz

VERSION = 2
SEED = 20261229
EMIN, EMAX = -(1 << 30), (1 << 30) - 2
MODES = ["HalfEven", "HalfUp", "HalfDown", "Down", "Up", "Floor", "Ceiling"]
MPFR_MODE = {
    "HalfEven": gmpy2.RoundToNearest,
    "Down": gmpy2.RoundToZero,
    "Up": gmpy2.RoundAwayZero,
    "Floor": gmpy2.RoundDown,
    "Ceiling": gmpy2.RoundUp,
}
PRECISIONS = [1, 2, 3, 4, 5, 8, 16, 24, 53, 63, 64, 65, 100, 113, 127, 128, 129,
              191, 192, 193, 200, 256, 257, 512, 1000]


def ctx(bits, rnd=gmpy2.RoundToNearest):
    return gmpy2.context(precision=bits, round=rnd, emin=EMIN + 1, emax=EMAX + 1)


# ---- operands: ('f', negative, m, e, p) is (-1)^negative * m * 2^e with m > 0 of at most p bits;
#      ('nan', p), ('inf', negative, p), ('zero', negative, p)

def F(negative, m, e, p):
    assert m > 0 and m.bit_length() <= p, (m, p)
    top = m.bit_length() - 1 + e
    assert EMIN <= top <= EMAX
    return ("f", negative, m, e, p)


def top_of(v):
    return v[2].bit_length() - 1 + v[3]


def to_mpfr(v):
    p = v[-1]
    with ctx(p):
        if v[0] == "nan":
            return mpfr("nan")
        if v[0] == "inf":
            return mpfr("-inf" if v[1] else "inf")
        if v[0] == "zero":
            return mpfr("-0" if v[1] else "0")
        _, negative, m, e, _ = v
        x = mpfr(mpz(m))
        x = gmpy2.mul_2exp(x, e) if e >= 0 else gmpy2.div_2exp(x, -e)
        assert x.rc == 0
        return -x if negative else x


def value_token(x):
    if gmpy2.is_nan(x):
        return "nan"
    if gmpy2.is_infinite(x):
        return "-inf" if x < 0 else "inf"
    if x == 0:
        return "-0" if gmpy2.is_signed(x) else "0"
    m, e = x.as_mantissa_exp()
    m, e = int(m), int(e)
    while m % 2 == 0:
        m //= 2
        e += 1
    return "%d:%d" % (m, e)


def operand_token(v):
    p = v[-1]
    if v[0] == "nan":
        return "%d:nan" % p
    if v[0] == "inf":
        return "%d:%s" % (p, "-inf" if v[1] else "inf")
    if v[0] == "zero":
        return "%d:%s" % (p, "-0" if v[1] else "0")
    _, negative, m, e, _ = v
    return "%d:%d:%d" % (p, -m if negative else m, e)


OPS = {
    "add": gmpy2.add,
    "sub": gmpy2.sub,
    "mul": gmpy2.mul,
    "div": gmpy2.div,
    "sqrt": gmpy2.sqrt,
    "fma": gmpy2.fma,
}


def run(op, xs, bits, rnd):
    with ctx(bits, rnd):
        return OPS[op](*xs)


# ---- the exact result of +, -, * and fma as (negative, m, e), for the tie below the smallest number
#      and for the integer reference; None when not available (special operands, far exponents)

def exact(op, vs):
    if op == "fma" and vs[2][0] == "zero" and vs[0][0] == "f" and vs[1][0] == "f":
        return exact("mul", vs[:2])                     # a * b + 0: the product alone
    if any(v[0] != "f" for v in vs):
        return None
    if op == "mul":
        a, b = vs
        return (a[1] != b[1], a[2] * b[2], a[3] + b[3])
    if op == "fma":                                     # the exact product, then the sum below
        a, b, c = vs
        a, b, op = ("f", a[1] != b[1], a[2] * b[2], a[3] + b[3]), c, "add"
    if op in ("add", "sub"):
        if len(vs) == 2:
            a, b = vs
        nb = b[1] != (op == "sub")
        if abs(a[3] - b[3]) > 40000:
            return None
        e = min(a[3], b[3])
        s = (-a[2] if a[1] else a[2]) * (1 << (a[3] - e)) + (-b[2] if nb else b[2]) * (1 << (b[3] - e))
        if s == 0:
            return None
        return (s < 0, abs(s), e)
    return None


def is_half_smallest(op, vs):
    """The exact result is exactly half the smallest number, 2^(EMIN - 1)."""
    if op == "div":
        if any(v[0] != "f" for v in vs):
            return False
        a, b = vs
        ma, ea, mb, eb = a[2], a[3], b[2], b[3]
        while ma % 2 == 0:
            ma //= 2
            ea += 1
        while mb % 2 == 0:
            mb //= 2
            eb += 1
        return ma == mb and ea - eb == EMIN - 1
    x = exact(op, vs)
    if x is None:
        return False
    _, m, e = x
    return m & (m - 1) == 0 and m.bit_length() - 1 + e == EMIN - 1


def round_int(negative, m, e, bits, mode):
    """(-1)^negative * m * 2^e rounded to bits, in integers: (m', e') or None beyond the range."""
    shift = m.bit_length() - bits
    if shift > 0:
        q, r = m >> shift, m & ((1 << shift) - 1)
        half = 1 << (shift - 1)
        if mode == "Down":
            up = False
        elif mode == "Up":
            up = r != 0
        elif mode == "Floor":
            up = r != 0 and negative
        elif mode == "Ceiling":
            up = r != 0 and not negative
        elif mode == "HalfUp":
            up = r >= half
        elif mode == "HalfDown":
            up = r > half
        else:
            up = r > half or (r == half and q & 1 == 1)
        m, e = q + up, e + shift
    top = m.bit_length() - 1 + e
    if top > EMAX or top < EMIN:
        return None
    while m % 2 == 0:
        m //= 2
        e += 1
    return "%d:%d" % (-m if negative else m, e)


def result(op, vs, bits, mode):
    xs = [to_mpfr(v) for v in vs]
    if mode in MPFR_MODE:
        return run(op, xs, bits, MPFR_MODE[mode])
    nearest = run(op, xs, bits, gmpy2.RoundToNearest)
    if is_half_smallest(op, vs):
        negative = gmpy2.is_signed(nearest)
        if mode == "HalfDown":
            return mpfr("-0" if negative else "0")
        with ctx(bits):
            s = gmpy2.mul_2exp(mpfr(1), 0)
            s = gmpy2.div_2exp(s, -EMIN)
            return -s if negative else s
    toward = run(op, xs, bits + 1, gmpy2.RoundToZero)
    if gmpy2.is_nan(toward) or gmpy2.is_infinite(toward) or toward == 0 or toward.rc != 0:
        return nearest
    m = abs(int(toward.as_mantissa_exp()[0]))
    while m % 2 == 0:
        m //= 2
    if m.bit_length() != bits + 1:
        return nearest                      # exact at bits
    with ctx(bits, gmpy2.RoundAwayZero if mode == "HalfUp" else gmpy2.RoundToZero):
        return gmpy2.mul_2exp(toward, 0)    # the tie: re-rounded to bits


CHECKED = [0]


def line(op, vs, bits, mode):
    r = value_token(result(op, vs, bits, mode))
    x = exact(op, vs)
    if x is not None:
        want = round_int(x[0], x[1], x[2], bits, mode)
        if want is not None:
            CHECKED[0] += 1
            if want != r:
                raise AssertionError("integer reference differs: %s %s %d %r: %s against %s" % (op, mode, bits, vs, r, want))
    return "%s %d %s = %s" % (mode, bits, " ".join(operand_token(v) for v in vs), r)


# ---- random operands

def mantissa(rng, p):
    if p == 1:
        return 1
    k = rng.random()
    if k < 0.50:
        return rng.getrandbits(p - 1) | (1 << (p - 1))
    if k < 0.60:
        return (1 << p) - 1
    if k < 0.70:
        return 1 << (p - 1)
    if k < 0.85:                                        # shorter than the precision
        q = rng.randint(1, p)
        return rng.getrandbits(q) | (1 << (q - 1))
    if k < 0.93:                                        # just above a power of two
        return (1 << (p - 1)) + rng.getrandbits(min(p - 1, 3))
    return (1 << p) - 1 - rng.getrandbits(min(p - 1, 3))    # just below


def number(rng, p, top=None, negative=None):
    m = mantissa(rng, p)
    if top is None:
        top = rng.randint(-90, 90)
    if negative is None:
        negative = rng.random() < 0.5
    return F(negative, m, top - (m.bit_length() - 1), p)


def precision(rng):
    k = rng.random()
    if k < 0.55:
        return rng.choice(PRECISIONS)
    if k < 0.90:
        return rng.randint(1, 300)
    if k < 0.99:
        return rng.randint(300, 2100)
    return rng.choice([4096, 10000])


def result_bits(rng, ps):
    k = rng.random()
    if k < 0.60:
        return max(ps)                                  # the rule of the operators
    if k < 0.75:
        return min(ps)
    return precision(rng)


def specials(p):
    return [("nan", p), ("inf", False, p), ("inf", True, p), ("zero", False, p), ("zero", True, p),
            F(False, 1, 0, p), F(True, 1, 0, p), F(False, 3, 2, max(p, 2)), F(True, 5, -7, max(p, 3))]


def all_modes(out, op, vs, bits):
    for mode in MODES:
        out.append(line(op, vs, bits, mode))


def one_mode(out, rng, op, vs, bits):
    out.append(line(op, vs, bits, rng.choice(MODES)))


# ---- the files

def gen_addsub(op, rng):
    out = []
    for a in specials(128):
        for b in specials(64):
            all_modes(out, op, [a, b], 128)
    for _ in range(260):                                # ordinary
        pa, pb = precision(rng), precision(rng)
        a = number(rng, pa)
        b = number(rng, pb, top=top_of(a) + rng.choice([0, 0, 1, -1, 2, -2, rng.randint(-70, 70)]))
        all_modes(out, op, [a, b], result_bits(rng, [pa, pb]))
    for _ in range(400):                                # small precisions: ties are frequent
        pa, pb = rng.randint(1, 12), rng.randint(1, 12)
        a = number(rng, pa, top=rng.randint(-6, 6))
        b = number(rng, pb, top=top_of(a) + rng.randint(-14, 14))
        all_modes(out, op, [a, b], rng.randint(1, 14))
    for _ in range(160):                                # cancellation: nearly opposite terms
        p = precision(rng)
        a = number(rng, p)
        m = a[2] + rng.choice([-3, -2, -1, 0, 1, 2, 3])
        if m <= 0 or m.bit_length() > p:
            m = a[2]
        b = F(a[1] == (op == "sub"), m, a[3], p)
        all_modes(out, op, [a, b], rng.choice([p, p, max(1, p // 2), rng.randint(1, 64)]))
    for _ in range(200):                                # around the rounding position, and far operands
        pa, bits = precision(rng), precision(rng)
        a = number(rng, pa)
        gap = rng.choice([bits - 1, bits, bits + 1, bits + 2, pa, pa + 1, bits + pa, 3000, 100000, 1 << 29])
        pb = rng.choice([1, 2, 5, 64, precision(rng)])
        b = number(rng, pb, top=top_of(a) - gap)
        all_modes(out, op, [a, b], bits)
        if rng.random() < 0.3:
            all_modes(out, op, [b, a], bits)
    for _ in range(40):                                 # the top of the range
        p = rng.choice([1, 2, 53, 64, 128, 200])
        a = number(rng, p, top=EMAX - rng.choice([0, 0, 1, 2]))
        b = number(rng, p, top=EMAX - rng.choice([0, 1, 5]), negative=a[1] != (op == "sub"))
        all_modes(out, op, [a, b], rng.choice([p, 1, 64]))
    for _ in range(80):                                 # the bottom: a difference below the smallest number
        p = rng.choice([2, 3, 4, 8, 64, 130])
        a = number(rng, p, top=EMIN + rng.choice([0, 0, 1, 2]))
        b = number(rng, p, top=EMIN + rng.choice([0, 0, 1]), negative=a[1] == (op == "sub"))
        all_modes(out, op, [a, b], rng.choice([p, 1, 2, 64]))
    return out


def gen_mul(rng):
    out = []
    for a in specials(128):
        for b in specials(64):
            all_modes(out, "mul", [a, b], 128)
    for _ in range(300):
        pa, pb = precision(rng), precision(rng)
        all_modes(out, "mul", [number(rng, pa), number(rng, pb)], result_bits(rng, [pa, pb]))
    for _ in range(400):
        pa, pb = rng.randint(1, 12), rng.randint(1, 12)
        all_modes(out, "mul", [number(rng, pa), number(rng, pb)], rng.randint(1, 16))
    for _ in range(60):                                 # the top of the range
        p = rng.choice([1, 2, 5, 64, 100])
        a = number(rng, p, top=1 << 29)
        b = number(rng, p, top=EMAX - (1 << 29) + rng.randint(-2, 1))
        all_modes(out, "mul", [a, b], rng.choice([p, 1, 3, 64]))
    for _ in range(120):                                # the bottom
        p = rng.choice([1, 2, 3, 5, 64])
        a = number(rng, p, top=-(1 << 29))
        b = number(rng, p, top=EMIN + (1 << 29) + rng.randint(-3, 1))
        all_modes(out, "mul", [a, b], rng.choice([p, 1, 2, 3, 64]))
    return out


def gen_div(rng):
    out = []
    for a in specials(128):
        for b in specials(64):
            all_modes(out, "div", [a, b], 128)
    for _ in range(300):
        pa, pb = precision(rng), precision(rng)
        all_modes(out, "div", [number(rng, pa), number(rng, pb)], result_bits(rng, [pa, pb]))
    for _ in range(400):
        pa, pb = rng.randint(1, 12), rng.randint(1, 12)
        all_modes(out, "div", [number(rng, pa), number(rng, pb)], rng.randint(1, 16))
    for _ in range(120):                                # exact quotients, and quotients a hair off exact
        pq, pb = rng.randint(1, 150), rng.randint(1, 150)
        q, b = number(rng, pq), number(rng, pb)
        m = q[2] * b[2] + rng.choice([0, 0, 1, -1])
        if m <= 0:
            m = q[2] * b[2]
        a = F(q[1] != b[1], m, q[3] + b[3], max(m.bit_length(), 1))
        all_modes(out, "div", [a, b], rng.choice([pq, pq, max(1, pq - 1), pq + 1, precision(rng)]))
    for _ in range(60):                                 # the top of the range
        p = rng.choice([1, 2, 5, 64, 100])
        a = number(rng, p, top=1 << 29)
        b = number(rng, p, top=(1 << 29) - EMAX + rng.randint(-1, 2))
        all_modes(out, "div", [a, b], rng.choice([p, 1, 3, 64]))
    for _ in range(120):                                # the bottom
        p = rng.choice([1, 2, 3, 5, 64])
        a = number(rng, p, top=-(1 << 29))
        b = number(rng, p, top=-(1 << 29) - EMIN + rng.randint(-1, 3))
        all_modes(out, "div", [a, b], rng.choice([p, 1, 2, 3, 64]))
    return out


def gen_sqrt(rng):
    out = []
    for a in specials(128):
        all_modes(out, "sqrt", [a], 128)
        all_modes(out, "sqrt", [a], 7)
    for _ in range(350):
        p = precision(rng)
        all_modes(out, "sqrt", [number(rng, p, negative=False)], result_bits(rng, [p]))
    for _ in range(400):
        p = rng.randint(1, 14)
        all_modes(out, "sqrt", [number(rng, p, top=rng.randint(-9, 9), negative=False)], rng.randint(1, 16))
    for _ in range(150):                                # exact squares, and a hair off
        pr = rng.randint(1, 150)
        r = number(rng, pr, negative=False)
        m = r[2] * r[2] + rng.choice([0, 0, 1, -1])
        if m <= 0:
            m = r[2] * r[2]
        a = F(False, m, 2 * r[3], m.bit_length())
        all_modes(out, "sqrt", [a], rng.choice([pr, pr, max(1, pr - 1), pr + 1, precision(rng)]))
    for _ in range(40):                                 # the ends of the range, both parities
        p = rng.choice([1, 2, 64, 200])
        top = rng.choice([EMAX, EMAX - 1, EMIN, EMIN + 1])
        all_modes(out, "sqrt", [number(rng, p, top=top, negative=False)], rng.choice([p, 1, 64]))
    return out


def gen_fma(rng):
    out = []
    sp = specials(128)
    for a in sp[:6]:
        for b in sp[:6]:
            for c in sp[:6]:
                for mode in ("HalfEven", "Floor", "Up"):
                    out.append(line("fma", [a, b, c], 128, mode))
    for _ in range(250):
        pa, pb, pc = precision(rng), precision(rng), precision(rng)
        a, b = number(rng, pa), number(rng, pb)
        c = number(rng, pc, top=top_of(a) + top_of(b) + rng.choice([0, 1, -1, 2, rng.randint(-80, 80)]))
        all_modes(out, "fma", [a, b, c], result_bits(rng, [pa, pb, pc]))
    for _ in range(300):
        pa, pb, pc = rng.randint(1, 10), rng.randint(1, 10), rng.randint(1, 12)
        a, b = number(rng, pa, top=rng.randint(-4, 4)), number(rng, pb, top=rng.randint(-4, 4))
        c = number(rng, pc, top=top_of(a) + top_of(b) + rng.randint(-14, 14))
        all_modes(out, "fma", [a, b, c], rng.randint(1, 16))
    for _ in range(150):                                # c cancels the product, or nearly
        pa, pb = rng.randint(1, 130), rng.randint(1, 130)
        a, b = number(rng, pa), number(rng, pb)
        m = a[2] * b[2]
        pc = rng.choice([m.bit_length(), max(1, m.bit_length() - rng.randint(1, 8)), pa])
        mc = m >> max(0, m.bit_length() - pc)
        mc += rng.choice([0, 0, 1])
        if mc.bit_length() > pc:
            mc -= 1
        c = F(a[1] == b[1], mc, a[3] + b[3] + max(0, m.bit_length() - pc), pc)
        all_modes(out, "fma", [a, b, c], rng.choice([pa, max(pa, pb), rng.randint(1, 70)]))
    for _ in range(100):                                # c far below or far above the product
        pa, pb, pc, bits = precision(rng), precision(rng), rng.choice([1, 3, 64, 200]), precision(rng)
        a, b = number(rng, pa), number(rng, pb)
        gap = rng.choice([bits, bits + 1, bits + 2, pa + pb, pa + pb + 1, 5000, 1 << 28])
        c = number(rng, pc, top=top_of(a) + top_of(b) + rng.choice([-gap, gap]))
        all_modes(out, "fma", [a, b, c], bits)
    # ---- the ends of the range (version 2): each block draws after the ones above, which stay as they were
    for _ in range(60):                                 # the top: the product at the limit, c pushes over or pulls back
        p = rng.choice([1, 2, 5, 64, 100, 130])
        a = number(rng, p, top=1 << 29)
        b = number(rng, p, top=EMAX - (1 << 29) + rng.randint(-2, 1))
        c = number(rng, rng.choice([1, 3, 64, 130]), top=EMAX - rng.choice([0, 0, 1, 2, 70, 300]))
        all_modes(out, "fma", [a, b, c], rng.choice([p, 1, 3, 64, 128]))
    for _ in range(80):                                 # the bottom: the product below or at the smallest number
        p = rng.choice([1, 2, 3, 5, 64, 130])
        a = number(rng, p, top=-(1 << 29))
        b = number(rng, p, top=EMIN + (1 << 29) + rng.randint(-3, 1))
        k = rng.random()
        if k < 0.35:
            c = ("zero", rng.random() < 0.5, 64)
        else:
            c = number(rng, rng.choice([1, 2, 3, 64]), top=EMIN + rng.choice([0, 0, 1, 2]))
        all_modes(out, "fma", [a, b, c], rng.choice([p, 1, 2, 3, 64, 128]))
    for _ in range(30):                                 # exactly half the smallest number, and a hair off it
        x = rng.randint(-(1 << 29), 0)
        a = F(rng.random() < 0.5, 1, x, rng.choice([1, 64]))
        b = F(rng.random() < 0.5, rng.choice([1, 1, 3]), EMIN - 1 - x - rng.choice([0, 1]), rng.choice([2, 64]))
        all_modes(out, "fma", [a, b, ("zero", rng.random() < 0.5, 64)], rng.choice([1, 2, 64, 128]))
    for _ in range(60):                                 # c cancels a product at the bottom: what is left is below the smallest
        pa, pb = rng.randint(2, 70), rng.randint(2, 70)
        a = number(rng, pa, top=-(1 << 29))
        b = number(rng, pb, top=EMIN + (1 << 29) + rng.choice([0, 1, 2, 3]))
        m = a[2] * b[2]
        e = a[3] + b[3]
        if m.bit_length() - 1 + e < EMIN:
            b = F(b[1], b[2], b[3] + 1, pb)
            e += 1
        keep = rng.randint(1, min(m.bit_length(), 64))   # c takes the top bits of the product
        drop = m.bit_length() - keep
        mc = m >> drop
        if mc.bit_length() - 1 + e + drop < EMIN:
            continue
        c = F(a[1] == b[1], mc, e + drop, max(keep, rng.choice([1, 64])))
        all_modes(out, "fma", [a, b, c], rng.choice([1, 2, 3, 64, 128]))
    return out


HEADER = """# FullFloat golden vectors: {name}
# generator: FullFloat/tools/gen_vectors.py version {version}, seed {seed} (per-file stream: random.Random('{seed}:{name}'))
# reference: gmpy2 {gmpy2} (MPFR {mpfr}); exponent range -2^30 <= E <= 2^30 - 2
# line: <mode> <bits> <precision>:<value> ... = <value>; a value is nan, inf, -inf, 0, -0 or <m>:<e> = m * 2^e
# modes: HalfEven = RNDN, Down = RNDZ, Up = RNDA, Floor = RNDD, Ceiling = RNDU; HalfUp, HalfDown derived (see the generator)
"""


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    target = os.path.join(here, "..", "vectors")
    os.makedirs(target, exist_ok=True)
    files = {
        "add": lambda r: gen_addsub("add", r),
        "sub": lambda r: gen_addsub("sub", r),
        "mul": gen_mul,
        "div": gen_div,
        "sqrt": gen_sqrt,
        "fma": gen_fma,
    }
    parser = argparse.ArgumentParser(description="FullFloat golden vectors (MPFR through gmpy2).")
    parser.add_argument("--check", action="store_true",
                        help="regenerate in memory and compare with the committed files; exit code 1 on a difference")
    parser.add_argument("names", nargs="*", metavar="name",
                        help="the files to write or check (default: all): " + ", ".join(files))
    args = parser.parse_args()                          # an unknown flag or name is an error, not a silent "0 files"
    for n in args.names:
        if n not in files:
            parser.error("unknown name '%s' (the names: %s)" % (n, ", ".join(files)))
    names = [n for n in files if not args.names or n in args.names]
    differences = 0
    for name in names:
        rng = random.Random("%d:%s" % (SEED, name))
        lines = files[name](rng)
        path = os.path.join(target, name + ".txt")
        if args.check:
            if not os.path.exists(path):
                print("%s: the file is missing" % name)
                differences += 1
                continue
            with open(path, newline="") as f:
                have = [l for l in f.read().replace("\r\n", "\n").split("\n") if l and not l.startswith("#")]
            bad = sum(1 for x, y in zip(have, lines) if x != y) + abs(len(have) - len(lines))
            if bad:
                first = next((i for i, (x, y) in enumerate(zip(have, lines)) if x != y), min(len(have), len(lines)))
                print("%s: %d of %d vectors differ; the first, vector %d:" % (name, bad, len(lines), first + 1))
                print("  file:      %s" % (have[first] if first < len(have) else "(none)")[:300])
                print("  generator: %s" % (lines[first] if first < len(lines) else "(none)")[:300])
                differences += 1
            else:
                print("%s: %d vectors, the same" % (name, len(lines)))
            continue
        mpfr_version = gmpy2.mpfr_version().replace("MPFR ", "")
        with open(path, "w", newline="\n") as f:
            f.write(HEADER.format(name=name, version=VERSION, seed=SEED, gmpy2=gmpy2.version(), mpfr=mpfr_version))
            f.write("\n".join(lines))
            f.write("\n")
        print("%s: %d vectors" % (name, len(lines)))
    print("checked against the integer reference: %d" % CHECKED[0])
    if args.check:
        if not names:
            print("nothing was checked")
            sys.exit(1)
        if differences:
            sys.exit(1)


if __name__ == "__main__":
    main()
