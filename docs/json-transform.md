# JSON transformation

`JSON_TRANSFORM(json, structure)` and `FROM_JSON` convert JSON into recursive lists and structs. Structures use objects for fields, one-element arrays for lists, and SQL type strings for scalar casts. Missing fields and JSON null become SQL null. Failed casts become null; `JSON_TRANSFORM_STRICT` and `FROM_JSON_STRICT` throw on failed casts. Invalid structures and malformed JSON raise `FormatException`.
