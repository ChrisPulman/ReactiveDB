# Conditional counts

Use `countif(predicate)` or its alias `count_if(predicate)` to count rows whose predicate is true. False and NULL (unknown) predicates do not increment the count. Both aliases return `BIGINT`: an empty input, a group or window frame with no true predicate, a group whose predicates are all NULL, and an aggregate `FILTER` that accepts no rows all return `0`, never NULL.

Both names support GROUP BY, grouping sets, HAVING, DISTINCT, FILTER, aggregate ORDER BY, and window frames including `EXCLUDE`. `DISTINCT` counts distinct true values, so it returns `1` when any accepted predicate is true and `0` otherwise. For example, `SELECT countif(i > 2) AS n FROM range(5) t(i)` returns 2, and `SELECT count_if(i > 0) AS n FROM range(0) t(i)` returns 0. Wildcards and missing or multiple arguments are rejected.

When a projection selects a conditional count directly, including with `FILTER` or `OVER`, its result is declared as `BIGINT`. `DESCRIBE`, derived tables and `CREATE TABLE ... AS SELECT` therefore keep `BIGINT` even when the query produces no rows.

## Behavior change

Earlier builds summed predicates as signed 128-bit integers and returned NULL for empty input, all-NULL input, empty window frames and filters that accepted no rows. That contradicted the specification (§15.4 `countif(BOOLEAN) -> BIGINT` and §23.2 `count_if`), and was corrected. Existing persisted columns created from the old behavior are not migrated automatically: tables materialized with `CREATE TABLE ... AS SELECT countif(...)` keep their stored declaration (typically `HUGEINT`) and any NULL counts. Recreate such tables, or update NULL counts with `COALESCE(n, 0)`, if they should follow the corrected semantics.
