# Half-to-even rounding

`ROUND_EVEN(value, precision)` and `ROUNDBANKERS(value, precision)` round midpoint values to the nearest even digit. Negative precision rounds to positions left of the decimal point. Either null argument produces null. `ROUND_BANKERS` is also supported.

For example, `ROUNDBANKERS(125, -1)` returns 120, while `ROUNDBANKERS(135, -1)` returns 140.
