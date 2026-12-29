# JSON inspection

`json_valid(value)` returns whether text is a valid JSON document. SQL NULL returns NULL.
`json_type(value[, path])` reports ARRAY, OBJECT, VARCHAR, BOOLEAN, NULL, BIGINT, UBIGINT or DOUBLE.
`json_array_length(value[, path])` returns the array size, or zero for other JSON values. Missing paths return SQL NULL. Malformed documents raise a format error except with json_valid.

`json_valid` and a cast to JSON check only the syntax. A document with a lone surrogate escape, such as `"\ud800"`, is valid JSON syntax, but it is not Unicode text. All functions that read such a document raise a format error with the character position.

Paths support JSON Pointer and field/index JSON paths, including negative indexes using [#-1]. A list of paths returns a list of results.
