# Constant-list index scans

Single-column primary, unique and grouped indexes support constant IN lists. Duplicate probes emit each row once; NULL and absent keys add no candidates. The original predicate is always evaluated. Expressions, subqueries and compound predicates retain sequential fallback. ORDER BY determines output order. EXPLAIN identifies the chosen index and IN decision.
