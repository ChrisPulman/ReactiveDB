# JSON table traversal

`SELECT ... FROM json_each(json[, path])` emits immediate object members or array elements. `json_tree` includes the selected root and all descendants in depth first parse order. A scalar produces one row; an empty container produces no `json_each` rows. SQL null inputs and missing paths produce no rows. Malformed JSON and malformed paths raise `FormatException`.

Arguments are bound SQL expressions or `NULL`. Paths use the existing JSONPath and JSON Pointer reader. Arguments remain data when the source is bound. Object keys count toward parse identifiers; array elements use zero based string keys. Selected subtrees retain original document identifiers. `json_each.parent` is always null; tree descendants reference their parent identifiers.

The visible columns are `key VARCHAR`, `value JSON`, `type VARCHAR`, `atom JSON`, `id UBIGINT`, `parent UBIGINT`, `fullkey VARCHAR`, and `path VARCHAR`. JSON values and scalar atoms are returned as JSON text; container and JSON null atoms are SQL null. Explicit projections can also read `json`, `root`, and `rowid BIGINT`. Wildcards exclude these virtual fields.

Projection, aliases, filtering, grouping, aggregates, ordering and pagination use the ordinary query pipeline. The document belongs to the enumeration and is disposed on completion, early disposal or cancellation. Repeated enumeration creates an independent document.

```sql
SELECT key, value, id FROM json_each('{"items":[1,2]}', '$.items') ORDER BY id;
SELECT type, count(*) FROM json_tree('[1,true,null]') GROUP BY type;
```

JSON functions on a preceding input use implicit lateral correlation. Explicit LATERAL and LEFT JOIN LATERAL preserve the same per-row evaluation semantics. Each document starts its own row identifiers; SQL NULL, empty containers and missing paths produce no rows, while a left join preserves the outer input.

```sql
SELECT e.n, j.value
FROM (VALUES (1, '[10]'), (2, '[20]')) AS e(n, doc),
     json_each(e.doc) AS j;
```

Arguments are bound expressions; JSON payloads are never substituted into query text. Array and object wildcard paths expand each matching subtree in selection order while retaining original document identifiers and paths. Partial column alias lists rename the visible columns; virtual fields retain their names.

Lateral sources expose json, root and rowid through explicit qualified projections and filters. Wildcards retain the eight visible columns. Dependent rowid values restart at zero for each document; left joins produce NULL virtual values for missing traversal rows.
