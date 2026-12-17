# Union functions

UNION_VALUE(tag := expression) constructs a single-member tagged union. UNION_TAG retains the tag when its member is null. UNION_EXTRACT reads that member case-insensitively. Unknown members and non-union sources fail. Null union sources propagate null.

Multi-member union declarations and casts are not supported by these constructors.
