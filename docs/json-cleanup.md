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

JSON constructor composition currently follows the shared SQL representation: JSON
results are strings. Consequently, json_array(json_normalize('[1]')) currently
produces ["[1]"] instead of [[1]]. Correcting this requires shared JSON
type metadata and constructor changes beyond these cleanup functions.
