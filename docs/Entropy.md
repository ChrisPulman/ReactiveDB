# Shannon entropy

`entropy(value)` measures the information content of a distribution in bits. It ignores null observations and returns zero for empty, all-null or constant inputs. `DISTINCT` gives each different value equal weight.

```sql
SELECT category, entropy(outcome) AS bits
FROM (VALUES ('A', 1), ('A', 1), ('A', 2), ('A', 3)) t(category, outcome)
GROUP BY category;
```

The result for A is 1.5 bits. Use `list_entropy([1, 1, 2, 3])` or `list_aggregate([1, 1, 2, 3], 'entropy')` for a list. An empty list returns zero and a null list returns null. The aggregate also accepts `FILTER` and window frames.
