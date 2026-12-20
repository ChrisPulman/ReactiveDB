# Collation in set operations

`UNION`, `UNION ALL`, `INTERSECT`, `INTERSECT ALL`, `EXCEPT`, and `EXCEPT ALL` resolve explicit collation for each aligned output column before reading rows. `UNION BY NAME` and `UNION ALL BY NAME` align these policies by case-insensitive column label and preserve policies on null-padded columns.

An explicit policy on either input propagates to the result. Two explicit policies must have the same canonical identity (for example, `nocase.noaccent` and `noaccent.nocase` are compatible). A conflict raises `FormatException` with `Conflicting collations.`, even for empty operands or `UNION ALL`. Unannotated inputs retain their existing comparison behavior.

```sql
SELECT 'É' COLLATE nocase.noaccent AS label
UNION
SELECT 'e' AS other;
```

This returns one row with the original spelling `É`. Distinct and multiset equality and hashing share the resolved policy. `UNION ALL` retains both rows while preserving the policy for later comparisons, grouping, ordering, or another set operation. Projection aliases, derived tables and CTEs retain the result policy.

Run `SetCollationTests` for regression coverage. `SetCollationBenchmarks` compares binary and composed policies over duplicate-heavy inputs across set modes.
