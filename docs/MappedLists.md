# Mapped list values

Mapped arrays and collections implementing IList use structural SQL equality, hashing and lexicographic order. Equal numeric elements share a group across compatible numeric types and container implementations. SQL list literals can be compared with mapped lists directly.

Null elements remain peers for grouping and sort after non-null elements. Shorter matching prefixes sort first. Byte arrays retain blob semantics. Lists must remain unchanged during query evaluation. Cyclic or more than 64 nested lists are rejected to bound recursive comparison.
