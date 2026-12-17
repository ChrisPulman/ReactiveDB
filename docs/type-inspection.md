# SQL type inspection

`typeof(expression)` returns the canonical SQL type name. `pg_typeof(expression)` returns the same name in lower case. Each accepts exactly one argument.

Explicit casts, declared table columns, derived fields, and typed conditional expressions retain their types even when their value is null. For example, `typeof(NULL::SMALLINT)` is `SMALLINT` and `pg_typeof(NULL::DECIMAL(9,2))` is `decimal(9,2)`. An untyped null reports the quoted type name `"NULL"` (`"null"` for the lower case spelling).

Decimal literals retain their represented precision and scale. Single precision types report `FLOAT`, including within nested declarations.

Names normalize aliases: `typeof(NULL::INT8)` returns `BIGINT`. Nested type inspection returns `VARCHAR`.

Mapped inputs and expression readers without declared type metadata infer the type from the value. Consequently an untyped computed null reports `"NULL"`, and mapped heterogeneous inputs can report different types across rows. Mapped decimal values without explicit declarations follow the existing persisted inference convention `DECIMAL(28,scale)`.
