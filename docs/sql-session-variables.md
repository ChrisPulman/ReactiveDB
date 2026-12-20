# SQL session variables

SET VARIABLE name = expression evaluates a scalar expression once and retains its CLR SQL value on the database handle. SELECT getvariable('name') reads it; missing names and SQL NULL return null. Names ignore case. RESET VARIABLE name removes the value and succeeds for missing names.

Variables share the existing session-setting lifetime: changes apply immediately, including inside write callbacks, and survive rollback. Separate handles have separate variables; values are not persisted to database files.
