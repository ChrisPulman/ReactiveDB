# TRY expressions

TRY(expression) evaluates its child independently for each row. Conversion, argument, and arithmetic errors become SQL NULL. Cancellation, memory exhaustion, I/O failures, and other infrastructure exceptions propagate. The child result declaration is retained.

Exactly one argument is required. Bind-time errors remain errors.

Current limitation: binding does not reject volatile child expressions or scalar subqueries; these require parser metadata validation.
