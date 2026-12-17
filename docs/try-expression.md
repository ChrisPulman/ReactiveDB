# TRY expressions

TRY(expression) evaluates its child independently for each row. Conversion, argument, and arithmetic errors become SQL NULL. Cancellation, memory exhaustion, I/O failures, and other infrastructure exceptions propagate. The child result declaration is retained.

Exactly one argument is required. Bind-time errors remain errors.

Binding rejects nested volatile functions, including UUID generators, RANDOM and sequence access, and scalar subqueries. This restriction also applies inside list lambda bodies. Deterministic lambdas remain valid. String literals containing those names are ordinary values.
