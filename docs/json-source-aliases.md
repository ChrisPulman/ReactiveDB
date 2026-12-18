# JSON source column aliases

JSON traversal sources accept a partial or complete list of visible column names: `SELECT j.k,j.v FROM json_each('[1]') j(k,v)`. Names replace columns in source order; unspecified columns retain their names. Names must be unique and at most eight labels are accepted. The virtual json, root and rowid fields remain accessible and are excluded from wildcard output. Correlated sources support the same syntax.
