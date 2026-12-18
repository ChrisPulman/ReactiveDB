# Typed map persistence

MAP columns retain ordered typed keys and nullable values through journal replay and checkpoint recovery. Nested maps use ordered entry pairs under a schema-directed $map envelope, preserving non-string keys without JSON property coercion. Existing scalar, list and struct encodings remain unchanged. Recovery validates entries through the declared map key and value types.
