# Map lookup defaults

SWITCH(key, map) reads the associated value. SWITCH(key, map, default) returns the default only for an absent key. A present key with a null value returns null. Null map or key operands return null. Nested keys use SQL structural equality. Other keys are [converted to the key type](MapValues.md). Invalid arity and non-map operands raise FormatException.
