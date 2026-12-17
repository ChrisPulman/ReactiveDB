# Percentage LIMIT

`LIMIT 25%` and `LIMIT 12.5% OFFSET 3` return a percentage of the completed query result. The row count is truncated toward zero and calculated before OFFSET. OFFSET skips rows before returning that many rows, capped by the rows remaining.

Filtering, projection, DISTINCT, grouping, window evaluation and ordering finish before the percentage is calculated. Set operations support percentage pagination on their final result and on parenthesized operands. Percentages must be between zero and 100 inclusive.

Percentages strictly between zero and 100 buffer completed rows to determine cardinality. The endpoints use ordinary pagination, so `LIMIT 0%` and `LIMIT 100%` need no extra buffer.
