# SQL macro arguments

A macro expands a SQL expression or table query at the call site. Use `CREATE MACRO` (or its `CREATE FUNCTION` synonym) to define one, `CREATE OR REPLACE` to replace it, and `IF NOT EXISTS` to retain an existing definition. `DROP MACRO [TABLE] [IF EXISTS] name` removes the visible macro.

## Typed parameters

Parameters may have a SQL type after the name. Typed and untyped parameters can be mixed, including optional parameters:

```sql
CREATE MACRO add_scaled(x INTEGER, factor, offset INTEGER := 2) AS x * factor + offset;
SELECT add_scaled(3, 4); -- 14
```

A typed parameter expands to `CAST((expression) AS type)` at each reference, including when the expression comes from a default. Conversion and errors follow normal SQL cast semantics. Unused parameters produce no cast. The declaration accepts registered scalar cast names and aliases, including `DECIMAL(precision,scale)` and `NUMERIC`. Composite and list type declarations remain outside this syntax. Argument count selects the overload.

## Defaults and named arguments

Declare required parameters first, followed by any optional parameters with `:=` and a SQL expression. A call may omit optional arguments, in which case their default expressions are substituted. A macro may also have no parameters.

```sql
CREATE MACRO add_to(x, increment := 2) AS x + increment;
SELECT add_to(3);                    -- 5
SELECT add_to(3, 4);                 -- 7
SELECT add_to(x := 3, increment => 4); -- 7
SELECT add_to(3, increment := 4);    -- 7
CREATE MACRO answer() AS 42;
SELECT answer();                     -- 42
```

Named arguments accept `:=` or `=>`. Parameter names match without regard to case. A required parameter can be supplied by name. Positional arguments must precede named arguments, and each parameter can be supplied only once. Unknown names, duplicate bindings, missing required arguments, excess arguments and positional arguments after named arguments are rejected with `FormatException`.

## Overloads

One definition can contain multiple signatures, separated by commas. Each signature has its own parameter list and body. All signatures must be scalar or all must be table macros.

```sql
CREATE MACRO combine(x, y := 2) AS x + y,
                    (a, b, c) AS a * b * c;
SELECT combine(3);       -- 5
SELECT combine(3, 4);    -- 7
SELECT combine(2, 3, 4); -- 24
```

Each signature accepts an inclusive range from its number of required parameters to its total number of parameters. These ranges must be disjoint. For example, `(x, y := 2)` accepts one or two arguments, so it cannot coexist with `(x)` or `(x, y)`. The argument count selects a signature first. The binder checks named arguments against the selected signature. Names do not disambiguate overlapping ranges. Invalid definitions and calls fail with `FormatException`.

Table macros support the same argument rules:

```sql
CREATE MACRO rows_after(n := 2) AS TABLE (SELECT i FROM range(5) AS r(i) WHERE i > n);
SELECT i FROM rows_after() ORDER BY i;       -- 3, 4
SELECT i FROM rows_after(n => 3) ORDER BY i; -- 4
```

## Schemas and search path

Permanent macros belong to a schema. Qualify a name as `schema.name` when creating, calling or dropping a macro. The schema must exist. Each part may be a word identifier or a double-quoted word identifier. A three-part catalog name is outside this macro grammar. An unqualified creation uses the first schema in the current search path. An unqualified call or drop looks for a temporary macro first, then the first matching permanent macro along the path. Names in different schemas can have the same spelling.

```sql
CREATE SCHEMA plant;
CREATE SCHEMA lab;
CREATE MACRO plant.adjust(x) AS x + 1;
CREATE MACRO lab.adjust(x) AS x + 10;
SET search_path = 'lab, plant';
SELECT adjust(2);       -- 12
SELECT plant.adjust(2); -- 3
DROP MACRO adjust;
SELECT adjust(2);       -- 3
RESET search_path;
```

`CREATE OR REPLACE` and `IF NOT EXISTS` apply to the chosen schema. An explicitly qualified call selects that schema instead of a temporary shadow. An unqualified `DROP MACRO` removes the visible temporary definition before looking along the path. `DROP TEMP MACRO` or `DROP MACRO temp.name` targets the temporary definition. A `TEMP` macro cannot be created in a permanent schema.

Unqualified calls inside a macro body resolve when the macro is invoked, using the invocation search path and visible temporary definitions. Qualify an inner call when it must always select a particular schema.

```sql
CREATE MACRO plant.increment(x) AS x + 1;
CREATE MACRO lab.increment(x) AS x + 10;
CREATE MACRO plant.wrapped(x) AS increment(x);
SET search_path = 'lab, plant';
SELECT plant.wrapped(2); -- 12
SET search_path = 'plant, lab';
SELECT plant.wrapped(2); -- 3
RESET search_path;
```

A schema containing macros is nonempty. `DROP SCHEMA` and `DROP SCHEMA ... RESTRICT` reject it. `DROP SCHEMA ... CASCADE` removes its macros along with its other objects, subject to the normal schema and relation constraints. Built-in schemas cannot be dropped.

Permanent macro definitions and their schema ownership survive journal recovery and checkpoints. Temporary macros and the search path are not persisted. After reopening, the default path is `main`, so qualify a recovered macro or set the path before calling it. As with other session settings, search path changes are not undone by rollback.

## Temporary macros

Use `CREATE TEMP MACRO` or `CREATE TEMPORARY MACRO` for a temporary definition. `FUNCTION` is also accepted in place of `MACRO`, and `OR REPLACE` may precede `TEMP` or `TEMPORARY`.

```sql
CREATE MACRO adjustment(x) AS x + 1;
CREATE TEMP MACRO adjustment(x) AS x + 10;
SELECT adjustment(1); -- 11
DROP TEMP MACRO adjustment;
SELECT adjustment(1); -- 2
```

A temporary macro shadows permanent macros with the same unqualified name on the search path. Temporary definitions belong to the [session](Schemas.md) that creates them. Closing a connection or returning a pooled lease removes its definitions. They are never persisted. Changes to them follow database snapshot behavior. `DROP MACRO` removes the visible definition, while `DROP TEMP MACRO` explicitly removes the temporary definition. Dropping a shadowing temporary macro makes the permanent definition visible again.

## Local variable shadowing

Lambda parameters and list-comprehension variables shadow macro parameters of the same name within their local scope. Macro parameters remain available outside that scope and can be captured when their names are not shadowed.

```sql
CREATE MACRO local_values(x) AS list_transform([1, 2], lambda x: x + 1);
CREATE MACRO with_offset(offset) AS [x + offset FOR x IN [1, 2]];
SELECT local_values(100); -- [2, 3]
SELECT with_offset(10);   -- [11, 12]
```

## Boundaries

- Defaults must form a suffix. A required parameter cannot follow an optional one.
- Direct self-recursion in a body or default is rejected. Expansion stops with `FormatException` if a query needs more than 32 passes or a single pass would substitute more than 1,048,576 UTF-16 code units across all calls. Repeated parameter uses and inserted casts count separately.
- A table macro is called after `FROM` or `JOIN`. Its expansion is a derived table, named after the macro unless an alias is supplied. A scalar macro is used as an expression.
- At creation the binder records parameter references in the body. Explicit `AS` aliases, qualified names, function names and named argument labels keep their original spelling. At invocation the binder renders parenthesized expressions for the SQL parser. Qualify columns that have the same names as parameters. Full lexical scoping for subqueries remains open.
- Views store expanded text, so subsequently dropping a macro does not change an existing view. Existing macros and their stored definitions remain readable. Catalog persistence and schema behavior are described in [Schemas](Schemas.md).

## Expansion costs

`SqlMacroTypedBenchmarks` compares substitution with equivalent explicit casts after verifying the SQL results. In a Windows x64 .NET 10 BenchmarkDotNet run with two warmups and eight 100 ms iterations, both approaches allocated 1.42 KB per call for one reference and 2.30 KB for three references. Typed expansion averaged 792 ns and 1,233 ns respectively. The explicit casts averaged 773 ns and 1,194 ns. These measurements cover expansion only. They exclude execution and database I/O.

The schema benchmark expands the same scalar body through a qualified call and
the first or last entry of a four-schema path. Reusing the token and edit lists
between passes and concatenating a single edit directly reduced allocation
from 1.70 to 1.10 KB per qualified expansion, from 1.44 to 1.06 KB on the first
path match and from 1.58 to 1.20 KB on the last. These Windows x64 .NET 10
BenchmarkDotNet short runs measure expansion only. Timing intervals overlapped.
