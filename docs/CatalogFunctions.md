# Catalog functions

`current_database()` and `current_catalog` return `reactivedb`, matching catalog metadata. `current_schema()` and `current_schema` return `main`.

`current_schemas(boolean)` returns a read-only SQL list containing `main`. Both boolean values have the same result because the embedded catalog has no implicit search schemas. A null argument returns null; other argument types are rejected. Function arity is checked while binding. These expressions require no dynamic code generation.
