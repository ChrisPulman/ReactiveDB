# SQL struct values

`struct_pack(name := expression, ...)` creates an ordered, read-only struct. Field names are identifiers and must be unique ignoring case. Values can be null, lists or nested structs. At least one field is required. The result implements `IReadOnlyDictionary<string, object?>` and retains field spelling and declaration order.

## Editing fields

Each operation returns a new read-only value. The source keeps its previous fields and values.

- `struct_update(s, name := expression, ...)` replaces existing values in place in the field order and appends new names.
- `struct_insert(s, name := expression, ...)` only appends new fields. An existing name raises an error.
- `struct_concat(s1, s2, ...)` combines fields in argument order. Names must be unique across the inputs, ignoring case.

```sql
SELECT struct_update(struct_pack(a := 1), A := 2, b := 3);
SELECT struct_insert(struct_pack(a := 1), b := NULL);
SELECT unnest(struct_concat(struct_pack(a := 1), struct_pack(b := 2)));
```

The final query projects two columns named `a` and `b`. When the field names are known at binding time, the planner can expand the edited struct directly. Mapped dictionaries can also be edited, but their fields are known only at runtime.

## Reading fields

`struct_extract(value, 'field')` reads a field ignoring case. `struct_extract_at(value, position)` reads a one-based field position. Null operands return null. Missing names, invalid positions, scalar operands and invalid argument counts are rejected. Brackets support named struct fields and can be chained with list indexing.

```sql
SELECT struct_pack(name := 'Ada', detail := struct_pack(score := 9)) AS person;
SELECT struct_pack(detail := struct_pack(score := 9))['detail']['SCORE'];
SELECT struct_extract_at(struct_pack(first := 10, second := 20), 2);
```

Struct constructors and accessors can be nested in scalar expressions, projections and filters. Struct fields currently require unquoted identifiers. Persistent struct columns remain unsupported.
