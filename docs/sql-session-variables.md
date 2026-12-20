# SQL session variables

SET VARIABLE name = expression evaluates a scalar expression once and retains its CLR SQL value on the database handle. SELECT getvariable('name') reads it; missing names and SQL NULL return null. Names ignore case. RESET VARIABLE name removes the value and succeeds for missing names.

Variables share the existing session-setting lifetime: changes apply immediately, including inside write callbacks, and survive rollback. Separate handles have separate variables; values are not persisted to database files.

A parenthesized SELECT, VALUES or WITH query can supply a scalar assignment. For example, `SET VARIABLE latest = (SELECT MAX(reading) FROM readings)` captures the value at assignment time. A transaction sees its staged writes. An empty result sets SQL null. Multiple rows or columns raise `FormatException`. Failure or cancellation before assignment preserves the previous value. The session lock is held only while publishing the completed value.
