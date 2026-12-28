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

Every finite `DOUBLE` has one exact number, which is the same on .NET 10 and .NET 11. An integral value is that integer. Any other value is the shortest decimal that reads back as the same `DOUBLE`. Comparisons, filters, joins, groups, `DISTINCT`, `MIN`, `MAX`, keys and indexes all use this number, so two different `DOUBLE` values are never equal.

```sql
SELECT 0.1::DOUBLE + 0.2::DOUBLE = 0.3 AS sum_equals,
       0.3::DOUBLE = 0.3 AS value_equals,
       9007199254740992::DOUBLE = 9007199254740993::BIGINT AS neighbor_equals;
-- false, true, false
```

The number does not depend on the runtime formatter. On .NET 10.0.13 and 10.0.14, the default text for 2<sup>-25</sup> and 2<sup>-958</sup> reads back as the next lower `DOUBLE`. ReactiveDB uses its own shortest digits for fractional `DOUBLE` values in [SQL text](IeeeFloatingPoint.md). Where several shortest decimals read back identically, it chooses the closest one, breaking ties with an even last digit.

A literal, a parameter or a `DECIMAL` value stored in a `DOUBLE` column becomes the nearest `DOUBLE`. This avoids a one-bit error on .NET 10 for some long decimals. The reverse [cast to DECIMAL](WideMath.md) rounds directly to the requested scale.

A file that an earlier version wrote on .NET 10 keeps its stored values. A `DOUBLE` value of 16 or more digits in such a file can differ by one bit from the literal that was written. To correct it, write the value again.

Integer and decimal keys retain their exact values and compare with that number. A `FLOAT` value is widened to `DOUBLE` first, so `0.1::FLOAT` differs from `0.1::DOUBLE` and from a `DECIMAL` column value of 0.1. A fixed-point literal compared with a `FLOAT` expression is read as `FLOAT`, so `reading = 0.1` finds the `FLOAT` value written as 0.1.

`RANGE` window frames measure distances between the same numbers. For a `FLOAT` sort key they use the shortest decimal of the `FLOAT` value, so `RANGE 0.1 PRECEDING` reaches from 0.3 to 0.2 for both types.

Keys and indexes of `DOUBLE` columns are rebuilt from the stored values when a file is opened. A file from an earlier version needs no migration.

Floating-point values outside the decimal range follow the same rule. At the edges of the `HUGEINT` range, comparison distinguishes exact integers from floating-point neighbors even when converting both to double would lose that distinction. Numeric keys with a matching hash still undergo an equality check.
