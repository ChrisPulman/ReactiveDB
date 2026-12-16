# Fixed array values

Use `array_value` when the number of elements matters. Supply at least one argument. Elements can be null. Indexing starts at one.

```sql
SELECT array_value(10, 20, 30)[2] AS second_coordinate;
CREATE TABLE points AS SELECT array_value(10, 20) AS coordinates;
INSERT INTO points VALUES ([30, 40]);
DESCRIBE points;
```

The inferred column is `INTEGER[2]`. A later write of `[30]` fails. In contrast, `[10, 20]` by itself constructs a variable-length list.

Use a direct cast to specify the type independently of observed rows. This also works when creating an empty table.

```sql
CREATE TABLE measurements AS
SELECT CAST(NULL AS DOUBLE[3]) AS reading WHERE FALSE;
```

Nested array dimensions are written from the inside out. For example, `array_value(array_value(1, 2))` produces one pair with type `INTEGER[2][1]`. Use explicit casts to resolve incompatible element types or preserve an unobserved dimension.
