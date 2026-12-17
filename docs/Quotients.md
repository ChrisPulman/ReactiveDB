# Quotients and remainders

`DIVIDE(a,b)` aliases `a // b`: integer operands truncate toward zero; floating operands use ordinary division. Decimal division produces a double.
`MOD(a,b)` aliases `a % b`: the remainder has the dividend sign. Exact operands with a zero divisor produce NULL.
`FDIV(a,b)` returns a double floor quotient. `FMOD(a,b)` computes `a - floor(a / b) * b`, so negative dividends can differ from MOD.
All four functions propagate NULL and require two arguments.

For example, `DIVIDE(-7,2)` is -3, `FDIV(-7,2)` is -4.0, `MOD(-7,2)` is -1 and `FMOD(-7,2)` is 1.0.
