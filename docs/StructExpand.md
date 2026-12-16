# Struct wildcard projections

Project a statically bound struct with s.* to return its fields in declaration order. Apply EXCLUDE, REPLACE and RENAME modifiers to those fields using ordinary wildcard syntax.

SELECT s.* EXCLUDE (b) RENAME (a AS first)
FROM (SELECT struct_pack(a := 1,b := 2,c := 3) AS s) t;

REPLACE expressions use the input query scope. Refer to a struct field explicitly as s.a in replacement expressions. Unknown excluded or renamed fields raise an argument error.
