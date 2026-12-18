# Binomial coefficients

BINOM(n, k) returns an exact Int128 coefficient. NULL propagates; negative operands fail and k greater than n returns zero. Fractional operands and invalid arity fail.

Symmetry reduces k, then gcd cancellation removes denominator factors before checked multiplication. This preserves fitting results even when naive intermediate products overflow. Oversized coefficients fail after a bounded number of steps, including for huge operands.
