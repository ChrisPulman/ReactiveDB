# Map JSON projection

SQL to_json(map(['b','a'], [2,1])) returns {"b":2,"a":1}. Map insertion order is preserved, including maps nested in arrays, structs and JSON constructors. String keys are escaped, booleans use lowercase names and numeric keys use invariant formatting. Values use recursive JSON conversion. Keys that produce the same property name raise FormatException.

Keys of every other type use the text of `CAST(key AS VARCHAR)`. Map construction rejects null keys. Numeric property names use invariant formatting, including the full HUGEINT range.
