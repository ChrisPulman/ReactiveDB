# SQL VARIANT values

`VARIANT` stores a value together with its underlying type. A column can hold different supported types in different rows. Cast an expression to `VARIANT` with `CAST` or `::VARIANT`, and cast a variant back to a compatible SQL type when needed.

```sql
CREATE TABLE readings (id INTEGER PRIMARY KEY, value VARIANT);
INSERT INTO readings VALUES (1, CAST(42 AS VARIANT));
INSERT INTO readings VALUES (2, CAST('ready' AS VARIANT));
INSERT INTO readings VALUES (3, CAST([10, 20, 30] AS VARIANT));
SELECT id, TYPEOF(value), VARIANT_TYPE(value) FROM readings;
SELECT CAST(value AS INTEGER) FROM readings WHERE id = 1;
SELECT 42::VARIANT;
```

`TYPEOF` identifies the SQL value as `VARIANT`. `VARIANT_TYPE` reports the underlying category, such as `INT32`, `VARCHAR`, `ARRAY` or `OBJECT`. `VARIANT_TYPEOF` includes immediate shape details for objects, arrays and decimals, such as `ARRAY(3)` or `DECIMAL(5, 2)`.

```sql
SELECT VARIANT_TYPEOF(CAST([10, 20, 30] AS VARIANT));
SELECT VARIANT_TYPE(CAST(struct_pack(name := 'Ada', score := 9) AS VARIANT), 'name');
```

SQL `NULL` remains SQL null when cast to `VARIANT`. A null inside an array or object is a variant null; its category is `VARIANT_NULL`. Missing paths are distinct from existing paths containing variant null: use `VARIANT_EXISTS` to distinguish them.

## Inspect and extract

| Function | Result |
| --- | --- |
| `VARIANT_TYPEOF(value)` | Underlying category with immediate shape details. |
| `VARIANT_TYPE(value[, path])` | Underlying category at the root or path. |
| `VARIANT_KEYS(value[, path])` | Object keys in ordinal order, or an empty array for a non-object. |
| `VARIANT_ARRAY_LENGTH(value[, path])` | Array length, or zero for a non-array. |
| `VARIANT_EXISTS(value, path)` | Whether a path exists, including a path whose value is variant null. |
| `VARIANT_EXTRACT(value, field)` | Variant child by direct object key or array position; null when missing. |
| `VARIANT_EXTRACT_STRING(value, path)` | Text at a path; null for a missing path or variant null. |
| `VARIANT_CONTAINS(value, needle)` | Whether the value or a descendant contains the requested value. |

```sql
SELECT VARIANT_KEYS(CAST(struct_pack(b := 2, a := 1) AS VARIANT));
SELECT VARIANT_ARRAY_LENGTH(CAST([10, 20, 30] AS VARIANT));
SELECT VARIANT_EXTRACT(CAST([10, 20, 30] AS VARIANT), 1);
SELECT VARIANT_EXTRACT_STRING(CAST(struct_pack(name := 'Ada') AS VARIANT), '$.name');
SELECT VARIANT_EXISTS(CAST(struct_pack(item := NULL) AS VARIANT), '$.item');
SELECT VARIANT_CONTAINS(CAST([10, 20, 30] AS VARIANT), CAST(20 AS VARIANT));
```

Inspection paths accept a direct key, an empty string or `$` for the root, JSON Pointer (for example `/items/0`), and paths such as `$.items[0]`. Bracketed JSON strings allow keys such as `$["some key"]`; JSON Pointer uses `~0` for `~` and `~1` for `/`. Array indices in paths are **zero-based**. Path-taking functions also accept a list of paths and return a list of corresponding results.

`VARIANT_EXTRACT` instead selects a direct key or an integer array position. Integer positions are **one-based**; negative positions count from the end, and zero is invalid. Object keys are case-sensitive and ordered ordinally.

Containment searches recursively. An object needle matches a subset of keys and values, while an array needle matches elements without regard to order. Object keys are not themselves searched as scalar values. Exact integer and decimal values compare numerically; floating-point values are compared separately from those exact values.

## C# API and supported values

`ReactiveDB.Variant.Create(object? value)` freezes a supported value into a `Variant`. `Value` exposes the frozen payload and `Type` exposes its category. Objects are read-only dictionaries with ordinally sorted string keys; arrays are read-only lists. `ToString()` renders containers as compact JSON and primitives as invariant text. Creating a variant from null produces a variant null in C#; this is distinct from a SQL null column.

```csharp
using ReactiveDB;

var value = Variant.Create(new Dictionary<string, object?>
{
    ["name"] = "Ada",
    ["scores"] = new object?[] { 10, 20, null },
});

string category = value.Type; // OBJECT
object? payload = value.Value;
string text = value.ToString();
```

Supported leaves are null, Boolean, signed and unsigned integers through 128 bits, `BigInteger`, `decimal`, `ExactDecimal`, `float`, `double`, `string`, `Blob`, `BitString`, `DateOnly`, `TimeOnly`, `DateTime`, `DateTimeOffset`, `TimeSpan` and `Guid`. Objects and arrays can contain supported leaves and nested containers. Unsupported values and nesting beyond 32 levels are rejected. Variants in table columns are persisted with their underlying types; use a compatible reader when reopening a database containing them.