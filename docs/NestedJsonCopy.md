# Nested values in JSON COPY

`COPY` transfers declared nested SQL values in both JSON Lines and JSON array
files. The default JSON export writes one object per line. Use `ARRAY true`
on export for a single array of row objects. Import accepts either form and
converts each nested value according to the target table declaration.

```sql
CREATE TABLE readings (
    id INTEGER,
    samples INTEGER[],
    site STRUCT(name VARCHAR, flags BOOLEAN[]),
    pair TUPLE(INTEGER, VARCHAR),
    choice UNION(number INTEGER, note VARCHAR),
    labels MAP(VARCHAR, INTEGER)
);
INSERT INTO readings VALUES
    (1, [2, 3], STRUCT_PACK(name := 'north', flags := [true, false]),
     ROW(7, 'seven'), UNION_VALUE(note := 'ready'), MAP(['a','b'], [1,2]));
COPY readings TO 'readings.jsonl';
COPY readings TO 'readings-array.json' (ARRAY true);

CREATE TABLE restored (
    id INTEGER,
    samples INTEGER[],
    site STRUCT(name VARCHAR, flags BOOLEAN[]),
    pair TUPLE(INTEGER, VARCHAR),
    choice UNION(number INTEGER, note VARCHAR),
    labels MAP(VARCHAR, INTEGER)
);
COPY restored FROM 'readings-array.json';
```

The JSON row has arrays for `samples` and `pair`, objects for `site` and
`labels`, and a single-member object such as `{"note":"ready"}` for
`choice`. Fixed arrays are also JSON arrays. Nested values can be combined
recursively, and SQL nulls become JSON nulls. Empty containers remain distinct
from null containers. Maps use JSON objects with scalar keys rendered as
property names. A map whose keys are lists, structs, unions, maps or tuples
is an array of entries such as `[{"key":{"x":1},"value":"a"}]`, and import
reads it back. Keys that cannot be represented distinctly as property names are
rejected.

On import, JSON array and object shapes must match the declared SQL types.
Fixed arrays and tuples require the declared length. A union object must have
exactly one declared member. Struct fields and union member names are matched
case-insensitively, and duplicate names under that comparison are rejected.
Map property names use ordinal comparison, so `"A"` and `"a"` are distinct,
but duplicate ordinal names are rejected. Map keys are converted to the
declared key type, and invalid or duplicate converted keys fail. At the
top-level row object, duplicate field names retain the existing
case-insensitive last-value-wins behavior.

Exact decimal and wide integer values are written as JSON numbers, retaining
their digits on typed import. Finite floating-point numbers are JSON numbers.
NaN and infinities are written as text because JSON has no native nonfinite
number syntax. Other scalar conversions follow the destination's declared
type. Quoted JSON strings remain strings, including the string `"null"`.

The host must grant a file transfer root. A failed import publishes no rows
from the COPY statement, and export is staged before publication. See [SQL
COPY](sql-copy.md) for path, format, record-size and transaction limits.
