# EXPLAIN SELECT

EXPLAIN binds a SELECT without enumerating its result. Rows contain explain_key and explain_value. Scan decisions come from index selection; projection, filter, order, limit, offset, aggregate and window decisions come from the bound pipeline. No cardinality or timing estimates are produced. EXPLAIN ANALYZE is unsupported.
