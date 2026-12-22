# JSON result schemas

Use a literal schema when every incoming measurement uses the same format. ReactiveDB compiles that schema once when binding the expression. The result keeps its SQL declaration even if a filter removes every row or all documents are null.

```sql
CREATE TABLE incoming (payload VARCHAR);
CREATE TABLE readings AS
SELECT from_json(payload, '{"device":"VARCHAR","samples":["DOUBLE"]}') AS reading
FROM incoming;

DESCRIBE readings;
```

The empty table has a column named `reading` of type `STRUCT(device VARCHAR, samples DOUBLE[])`. A JSON string in the schema names a SQL type. A single-element array describes a list. An object describes ordered fields. Field lookup in the input document is case-sensitive. Missing fields and JSON nulls become SQL nulls.

`JSON_TRANSFORM` and `FROM_JSON` return null for a failed scalar conversion. Their `_STRICT` variants raise an error. Malformed documents and unsupported target types are errors when evaluated. SQL null inputs short-circuit conversion. A schema expression that varies by row is evaluated for each row. Empty objects and object keys outside the SQL field-name grammar can still be converted as values, but do not supply a static record declaration.

## Choosing a result type

| Expression | Declared result |
| --- | --- |
| `JSON_GROUP_ARRAY`, `JSON_GROUP_OBJECT`, `JSON_GROUP_STRUCTURE` | `JSON`, including window projections |
| `JSON_VALID`, `JSON_CONTAINS` | `BOOLEAN` |
| `JSON_STRUCTURE` | `JSON` |
| `JSON_TYPE` | `VARCHAR` |
| `JSON_ARRAY_LENGTH` | `UBIGINT` |
| `JSON_KEYS` | `VARCHAR[]` for a single object |
| `JSON_EXTRACT`, `JSON_VALUE` | `JSON` for a single selection |
| `JSON_EXTRACT_STRING`, `JSON_EXISTS` | `VARCHAR` and `BOOLEAN` respectively for a single selection |

A list of paths adds a list dimension. For extraction and key enumeration, a wildcard also adds a dimension. For example, `JSON_KEYS(payload, '$[*]')` produces `VARCHAR[][]`. A list containing only wildcard paths adds both dimensions. Mixed literal path lists use value inference. For paths supplied by a column, extraction uses the path column's scalar or list declaration. Key enumeration leaves the result shape to runtime inference. Use a literal path when you need the wildcard dimension declared on an empty result.

## Embedding documents

```sql
SELECT json_group_array(json(v)) AS documents,
       json_group_array(v) AS strings
FROM (VALUES ('[1]')) data(v);
```

The first result is `[[1]]`. The second is `["[1]"]`. The explicit JSON conversion tells the aggregate to embed the array. The original character column is serialized as text. Empty aggregate inputs return SQL null while retaining a JSON declaration.

## Transformation cost

`JsonTransformBenchmarks` reads 1,024 stored documents and serializes each converted record. Both queries check every output during setup. On Windows x64 with .NET 10, an in-process BenchmarkDotNet run with four warmups and ten measurement iterations measured the following means.

| Schema source | Time for 1,024 rows | Allocated per query |
| --- | ---: | ---: |
| Literal | 865 µs | 1.16 MB |
| Column with the same schema on each row | 1,347 µs | 2.04 MB |

The literal path reuses its converter. The column path must support a different schema on every row. Sizing arrays from the document length and records from the schema reduced allocations from 1.22 MB and 2.09 MB respectively on this workload.
