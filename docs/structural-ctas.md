# CTAS column types (R15)

`CREATE TABLE AS SELECT` takes each column type from its expression, not from the values. An empty, all-null or filled source gives the same table.

```sql
CREATE TABLE orders (quantity INTEGER);
CREATE TABLE minimums AS SELECT greatest(quantity, 1.5) AS v FROM orders;
INSERT INTO minimums VALUES (2.7);
SELECT v FROM minimums;
-- 2.7
```

A few expressions have no single type: `row(...)`, `regexp_extract` with a list of names, a field name or date unit that comes from a column, and operands without a common type. The statement then fails before it creates the table:

```text
Column 'v' has no declared type; use CAST to give its expression a type.
```

A JSON path from a column can select a list although the expression has the type `JSON` or `VARCHAR`. Such a value also fails and asks for a `CAST`. An untyped `NULL` declares INTEGER.

A column that an application maps without an SQL type is the only exception. Its values give the type, including structure fields, lists and nested structures. Field values participate in the same scalar widening and list dimension checks as top-level columns, null fields default to INTEGER, and incompatible field sets fail. Without a non-null value the statement fails and asks for a `CAST`.

Example: CREATE TABLE materialized AS SELECT struct_pack(a := [1,2]) AS v.

Grouped `list` and `array_agg` calls take `T[]`, and `min`, `max`, `first`, `last`, `any_value`, `arbitrary` and `mode` take `T`, from a typed argument before any group is read. `string_agg`, `group_concat` and `listagg` always store VARCHAR, `bool_and` and `bool_or` always store BOOLEAN, and `countif` and `count_if` always store BIGINT. Empty and all-null inputs therefore keep the element type, including inside structures and derived tables. For example, `CREATE TABLE names AS SELECT list(s) AS v FROM src WHERE false` stores `v` as VARCHAR[] when `s` is VARCHAR, and `max(s)` stores VARCHAR. The global aggregate still produces one null row. Journal replay and checkpoint recovery preserve the declaration.
