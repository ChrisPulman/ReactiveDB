# Map JSON projection

SQL to_json(map(['b','a'], [2,1])) returns {"b":2,"a":1}. Map insertion order is preserved, including maps nested in arrays, structs and JSON constructors. String keys are escaped, booleans use lowercase names and numeric keys use invariant formatting. Values use recursive JSON conversion. Unsupported key types and keys that produce the same property name raise FormatException.
