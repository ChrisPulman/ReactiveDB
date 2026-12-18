# Recursive type replacement

`REPLACE_TYPE(value, source_type, target_type)` recursively casts matching types inside structs, lists and fixed arrays. Supply type references as typed nulls, such as `NULL::VARCHAR`. Reference values are never evaluated. Unmatched fields retain their types and nulls remain null. Invalid conversions fail with a format error.

Example: `SELECT replace_type(['42']::VARCHAR[], NULL::VARCHAR, NULL::INTEGER)` returns an integer list containing 42. Composite source types can replace an entire matching subtree. The resulting declaration is retained for derived projections and type inspection.
