# Expression name inspection

`ALIAS(expression)` returns a VARCHAR expression label at binding time, including for NULL operands. The operand is validated but never evaluated. Column references return their unqualified binding name; arithmetic expressions receive parenthesized names using operator precedence.

A whole projection with an explicit alias returns that alias: `SELECT alias(42+1) AS result` returns `result`. Use `concat(alias(42+1)) AS result` to inspect the operand name `(42 + 1)` instead. Aliases exported by derived tables are ordinary bound column names.

Invalid argument counts and unbound identifiers are rejected during binding.

Explicit labels also apply in grouped and window selections. For example, `SELECT alias(i) AS label, count(*) FROM (VALUES (1),(1)) t(i) GROUP BY i` returns the label `label` with a count of 2; `SELECT alias(row_number() OVER ()) AS label FROM (VALUES (1)) t(i)` returns `label`. Generated names have a nesting budget of 256 and report a format error when exceeded.
