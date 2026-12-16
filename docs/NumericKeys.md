# Numeric ordering and keys

ReactiveDB uses the same numeric equality rules for grouping, joins, `DISTINCT` and list membership. Signed zeros share a key. Negative infinity sorts below every finite value. Positive infinity follows every finite value. All NaN values compare equal to one another and sort last among numbers.

```sql
SELECT v, count(*) AS occurrences
FROM (VALUES (1e100), (1e100), (0e0), (-0e0)) t(v)
GROUP BY v
ORDER BY v;
-- 0, 2
-- 1e100, 2
```

Integer and decimal keys retain their exact values. ReactiveDB normalizes floating-point keys within the decimal range using the target runtime's decimal conversion. The .NET 10 and .NET 11 runtimes can convert a binary fraction such as `0.1` to different decimal values. Use the same explicit numeric type for both sides of a join when fractional precision matters.

Larger floating-point values can participate in comparisons and hashing without first fitting into a decimal. At the edges of the `HUGEINT` range, comparison distinguishes exact integers from floating-point neighbors even when converting both to double would lose that distinction. Numeric keys with a matching hash still undergo an equality check.
