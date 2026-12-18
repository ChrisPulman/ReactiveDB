# Query schema metadata

Use stream.QuerySchemaAsync with SELECT name, type FROM parquet_schema('input') and an explicit cancellation token.

The stream must be readable and seekable and remains open. Only footer metadata is read, including for files with no row groups. Rows retain preorder and include root and group nodes. file_name is always input. Optional absent metadata produces SQL NULL; absent child count differs from explicit zero.

Columns are file_name, name, type, type_length, repetition_type, num_children, converted_type, scale, precision, field_id, logical_type, sql_type, column_id and field_path. The neutral sql_type name describes the derived SQL type. column_id starts at zero. Filtering, projection, ordering and COUNT use the regular SQL query implementation.

`field_path` is a read-only list of exact field-name segments, excluding the root. The root has an empty list. A literal field named `a.x` has one segment, unlike the nested field `x` inside `a`, which has two. Use `LIST_EXTRACT(field_path, 1)` to select the first segment.
