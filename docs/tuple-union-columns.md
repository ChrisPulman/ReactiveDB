# Tuple and union columns

`TUPLE` declares an ordered, fixed-length collection of values. `UNION` declares a value with one active named member. The following table stores both types.

```sql
CREATE TABLE events (
    id INTEGER PRIMARY KEY,
    pair TUPLE(INTEGER, VARCHAR),
    choice UNION(i INTEGER, s VARCHAR)
);

INSERT INTO events VALUES (1, ROW(7, 'seven'), union_value(s := 'text'));
INSERT INTO events VALUES (2, ROW(8, NULL), union_value(i := 42));
```

The tuple's positions have the types in the declaration, in order. `ROW` constructs an unnamed tuple. Use one-based indexing, `struct_extract` or `struct_extract_at` to access a field.

```sql
SELECT pair[1], pair[2], struct_extract(pair, 1) FROM events WHERE id = 1;
-- 7, 'seven', 7
```

Construct a union explicitly with `union_value` and exactly one named argument. The name identifies the active member. `union_tag` returns that name. `union_extract` retrieves the member when the requested name matches.

```sql
SELECT union_tag(choice), union_extract(choice, 'S') FROM events WHERE id = 1;
-- 's', 'text'
```

Member names are matched without regard to case. Values stored in a declared union use the spelling of the member in the declaration as their canonical tag. Extracting a declared but inactive member returns NULL. An unknown member on a non-null union raises a conversion error. See [tagged unions](TaggedUnions.md) for result declarations and common-type promotion.

## Nulls

A null column and a union whose active member is null are distinct. The following queries show how to tell them apart.

```sql
INSERT INTO events VALUES (3, NULL, NULL);
INSERT INTO events VALUES (4, ROW(NULL, 'four'), union_value(s := NULL));

SELECT union_tag(choice), union_extract(choice, 's') FROM events WHERE id = 3;
-- NULL, NULL
SELECT union_tag(choice), union_extract(choice, 's') FROM events WHERE id = 4;
-- 's', NULL
```

Likewise, a null tuple column is distinct from a tuple containing null positions. Usual column constraints apply to the column declaration.

## Conversion and nesting

Each tuple position and the active union member is converted using its declared child type. The declared tuple length must match the value's length. Tuple and union types can be nested, including in list types with the `[]` suffix. `CAST` and `TRY_CAST` accept these declared types as targets.

```sql
CREATE TABLE batches (
    id INTEGER PRIMARY KEY,
    entries TUPLE(INTEGER, UNION(code INTEGER, note VARCHAR))[]
);
INSERT INTO batches VALUES (1, [ROW(10, union_value(note := 'ready'))]);

SELECT CAST(ROW('7', 'seven') AS TUPLE(INTEGER, VARCHAR))[1];
-- 7
SELECT TRY_CAST(ROW('bad', 'seven') AS TUPLE(INTEGER, VARCHAR));
-- NULL
```

An unknown union tag, an invalid child value, or a tuple with the wrong number of positions fails conversion with `FormatException`. A failed write is rejected atomically. `TRY_CAST` returns null for a failed conversion. `CAST` reports the conversion error. The union scalar functions also reject invalid arguments and unknown extraction names on non-null unions.

```sql
-- These statements fail because of tuple length, an unknown tag and an unknown member.
INSERT INTO events VALUES (5, ROW(1), union_value(i := 1));
INSERT INTO events VALUES (6, ROW(1, 'one'), union_value(other := 1));
SELECT union_extract(union_value(i := 1), 's');
```

## Comparison and keys

Tuple comparisons examine fields from left to right. If one tuple is a prefix of another, the shorter tuple sorts first. Union comparisons check the label without regard to case and then compare the active values. Grouping and primary keys use the same field contents after conversion and reopening.

## Persistence

Tuple and union column values survive storage and reopening. Their persisted cell representation is a JSON array for a tuple and a single-property JSON object for a union, with the property name carrying the active tag. A null union column remains distinct from an object whose active member is null. On reading, these representations are converted back according to the declared child types. This support does not change the schema or file format version.

## Conversion benchmarks

On Windows x64 with .NET 10, `SqlTaggedValueBenchmarks` measured 64 bytes per conversion for a two-field tuple and 256 bytes for a named struct containing the same integer and string. Converting a union with a case-normalized string tag allocated 32 bytes for both two-member and eight-member declarations. These in-process measurements cover conversion after binding. They exclude SQL parsing, persistence and query execution.
