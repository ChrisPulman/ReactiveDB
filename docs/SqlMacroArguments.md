# SQL macro arguments

A macro expands a SQL expression or table query at the call site. Macro names are database-wide. Use `CREATE MACRO` (or its `CREATE FUNCTION` synonym) to define one, `CREATE OR REPLACE` to replace it, and `IF NOT EXISTS` to retain an existing definition. `DROP MACRO [TABLE] [IF EXISTS] name` removes a macro.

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

Named arguments accept `:=` or `=>`; parameter names match without regard to case. A required parameter can be supplied by name. Positional arguments must precede named arguments, and each parameter can be supplied only once. Unknown names, duplicate bindings, missing required arguments, excess arguments and positional arguments after named arguments are rejected with `FormatException`.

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

## Boundaries

- Defaults must form a suffix. A required parameter cannot follow an optional one. Parameter types and temporary macros are not supported.
- Direct self-recursion in a body or default is rejected. Indirect recursion is limited by the expansion pass limit.
- A table macro is called after `FROM` or `JOIN`. Its expansion is a derived table, named after the macro unless an alias is supplied. A scalar macro is used as an expression.
- At creation the binder records parameter references in the body. Explicit `AS` aliases, qualified names, function names and named argument labels keep their original spelling. At invocation the binder renders parenthesized expressions for the SQL parser. Qualify columns that have the same names as parameters. Full lexical scoping for subqueries and lambda variables remains open.
- Views store expanded text, so subsequently dropping a macro does not change an existing view. Existing macros and their stored definitions remain readable. Catalog persistence and schema behavior are described in [Schemas](Schemas.md).
