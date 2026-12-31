# Discovering SQL functions

Query `reactivedb_functions()` to explore selected built-in SQL signatures and the scalar and table macros captured by the catalog. It is a zero-argument table function, so ordinary SQL projection, filtering and ordering apply.

```sql
SELECT function_name, function_type, parameters, parameter_types, return_type, varargs
FROM reactivedb_functions()
WHERE function_name = 'array_length'
ORDER BY array_length(parameter_types);
```

Each row represents one recorded signature. The example shows the one- and two-argument `array_length` overloads. Filter on `function_name` to see the signatures for one name, including overloads with different argument types or arities. Names are unqualified in this column. For macros, use `schema_name` as well to distinguish definitions in different schemas.

```sql
SELECT schema_name, function_name, function_type, parameters, parameter_types, macro_definition
FROM reactivedb_functions()
WHERE function_type IN ('macro', 'table_macro')
ORDER BY schema_name, function_name, function_oid;
```

`parameters` and `parameter_types` are corresponding lists of names and declared types for the fixed arguments. `return_type` describes the recorded result, and `function_type` distinguishes scalar, aggregate and table functions from scalar and table macros. Macro entries include their definition where available. Temporary macros report the `temp` schema and `temporary = true`.

`ANY` represents polymorphic or otherwise general metadata, not a promise that every type or combination will bind or execute. A concrete result may depend on the arguments or SQL expression. `varargs` describes the repeated argument type following the fixed parameters when present. SQL null in this column means no variadic tail is recorded for that row. For example, `concat` and `concat_ws` report an `ANY` tail after their required arguments, and `json_array` and `json_object` report an `ANY` tail. `json_object` still requires an even number of key/value arguments.

```sql
SELECT function_name, parameters, parameter_types, varargs, return_type
FROM reactivedb_functions()
WHERE function_name IN ('concat', 'concat_ws', 'json_array', 'json_object')
ORDER BY function_name;
```

The built-in entries include signatures across numeric and bit operations, text, temporal functions, lists, vectors, maps, JSON, aggregates and series. Aliases with their own rows name the canonical function in `alias_of`: `strpos` reports `instr` and `mean` reports `avg`. The column is null for canonical names and macros. Built-ins are marked `internal = true` and have negative `function_oid` values. These IDs identify catalog entries and should not be treated as durable application identifiers across versions or catalog changes. Macro entries have their own catalog identities and schema attribution.

Functions of a loaded [application extension](application-extensions.md) are listed with the type `scalar`, `table` or `aggregate`. A table function has the return type `TABLE`.

The catalog is a discovery aid, not an exhaustive list of everything the SQL engine can execute. Missing entries do not establish that a function is unsupported. A listed signature does not replace the function's type, value, context or extension requirements. Descriptive fields such as `description`, `comment`, `examples`, `stability` and `categories` may be null. See [Native SQL catalog](NativeCatalog.md) for related catalog functions and snapshot considerations.
