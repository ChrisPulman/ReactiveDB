# List concatenation

Use `list_concat`, `list_cat`, `array_concat` or `array_cat` to combine lists. Null list arguments are skipped, while null elements are preserved.

```sql
SELECT list_concat([1,NULL], NULL, [2]);
SELECT [1,NULL] || [2];
SELECT concat([1], NULL, [2]);
```

The `||` operator returns null when either operand is null. The functions return a read-only list without changing their inputs.
