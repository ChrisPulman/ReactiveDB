# Merge shorthand column mapping

Bare `MERGE` actions `UPDATE` and `INSERT` match source column names to target columns, ignoring case. Reordering source columns does not change their meaning. Explicit `BY NAME` has the same behavior. Use `BY POSITION` to map source positions to the complete target column list.

```sql
CREATE TABLE stock (id INT PRIMARY KEY, qty INT DEFAULT 1);
INSERT INTO stock VALUES (1, 4);
MERGE INTO stock t
USING (VALUES (7, 1), (8, 2)) s(qty, id)
ON t.id = s.id
WHEN MATCHED THEN UPDATE
WHEN NOT MATCHED THEN INSERT
RETURNING merge_action, id, qty;
```

This updates identifier 1 to quantity 7 and inserts identifier 2 with quantity 8. A shorthand update leaves target columns absent from the source unchanged. A shorthand insert supplies ordinary declared defaults for omitted columns. Unknown or duplicate target names fail during binding, including when the source is empty. Explicit assignment and insert value lists retain their existing mapping rules.

This changes the earlier implicit positional shorthand behavior. Existing positional statements can preserve their mapping with `UPDATE BY POSITION` or `INSERT BY POSITION`.

`SqlMergeShorthandTests` verifies reordered and partial inputs, explicit modes, stored results, returned values and empty-input validation. The `MergeShorthandNames` and `MergeShorthandPositions` microbenchmarks in `SqlMutationJoinBenchmarks` compare binding and execution over the same 256 matched rows. Run them with `dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter "*SqlMutationJoinBenchmarks.MergeShorthand*"`.
