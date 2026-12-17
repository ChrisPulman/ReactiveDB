# JSON object keys

`json_keys(document[, path])` returns object property names in document order.
Paths accept JSON Pointer and JSONPath field and zero-based array access.
A list of paths returns one key list per path. Missing paths and SQL NULL
produce NULL; arrays, scalars and JSON null produce empty key lists.
Invalid JSON and incompatible arguments produce a format error.
