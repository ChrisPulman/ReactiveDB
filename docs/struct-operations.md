# Struct inspection

struct_keys returns field names in order. struct_values returns a tuple preserving individual field types. struct_contains searches values and returns null for a null probe. struct_position (also struct_indexof) returns the first one-based matching position, including null fields, or null for a missing value. Null containers propagate null. Keys require a named struct; the other operations also accept tuples.
