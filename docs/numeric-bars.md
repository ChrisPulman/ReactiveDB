# Numeric bars

`bar(value, minimum, maximum[, width])` renders a proportional Unicode bar, padded with spaces. Width defaults to 80 and must be finite and between 1 and 1000 inclusive. Fractional blocks represent eighths of a character. Values at or below the minimum produce an empty bar; values at or above the maximum produce a full bar. Any null argument yields null.

```sql
SELECT bar(5, 0, 20, 10); -- ██▌ followed by seven spaces
```
