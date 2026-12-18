# JSON cleanup

`json_normalize(document)` sorts object keys recursively using UTF-8 byte ordering.
Array order is preserved. Equal duplicate keys keep their original relative order.

`json_strip_nulls(document)` recursively removes object members with JSON null
values. Null array elements and scalar JSON null remain present. Other members
retain their original order. Both functions take exactly one argument; SQL NULL
returns SQL NULL and invalid JSON raises a format error.

Numbers retain their original numeric tokens, including large integers and
high precision decimal fractions. Strings and property names are escaped as valid
JSON. Outputs are compact.

```sql
SELECT json_normalize('{"b":2,"a":1}');
-- {"a":1,"b":2}
SELECT json_strip_nulls('{"a":[null,{"b":null,"c":1}]}');
-- {"a":[null,{"c":1}]}
```

Cleanup functions retain the SQL `JSON` declaration, including through direct
derived projections. `json_array(json_normalize('[1]'))` produces `[[1]]`.
Plain VARCHAR values containing JSON text remain quoted strings in constructors.
