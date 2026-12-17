# Structural CTAS inference (R15)

CREATE TABLE AS SELECT infers structure fields recursively, including lists and nested structures. Field values participate in the same scalar widening and list dimension checks as top-level columns. Null fields default to INTEGER when no non-null value establishes their type. Incompatible field sets fail instead of discarding fields.

Example: CREATE TABLE materialized AS SELECT struct_pack(a := [1,2]) AS v.
