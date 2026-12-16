# SQL struct values

`struct_pack(name := expression, ...)` creates an ordered, read-only struct. Field names are identifiers and must be unique ignoring case. Values can be null, lists or nested structs. At least one field is required. The result implements `IReadOnlyDictionary<string, object?>` and retains field spelling and declaration order.

`struct_extract(value, 'field')` reads a field ignoring case. `struct_extract_at(value, position)` reads a one-based field position. Null operands return null. Missing names, invalid positions, scalar operands and invalid argument counts are rejected. Brackets support named struct fields and can be chained with list indexing.

```sql
SELECT struct_pack(name := 'Ada', detail := struct_pack(score := 9)) AS person;
SELECT struct_pack(detail := struct_pack(score := 9))['detail']['SCORE'];
SELECT struct_extract_at(struct_pack(first := 10, second := 20), 2);
```

Struct constructors and accessors can be nested in scalar expressions, projections and filters. Struct fields currently require unquoted identifiers. Persistent struct columns remain unsupported.
