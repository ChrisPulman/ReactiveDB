# Decimal average

decimal_average(x) ignores null observations and returns null for empty input. It sums decimal coefficients exactly and rounds only the final division, choosing the even coefficient at either sign of a midpoint. The result retains the decimal input scale. Mixed runtime scales use the largest observed scale. Non-decimal non-null inputs are rejected.

For example, SELECT decimal_average(v) FROM (VALUES (1.00),(1.05),(NULL)) t(v) returns 1.02.
