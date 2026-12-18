# MAKE_TYPE

MAKE_TYPE constructs validated TYPE values. Scalar names are case insensitive. DECIMAL accepts integer precision and scale; LIST accepts a child TYPE; MAP accepts key and value TYPEs; ARRAY accepts a child TYPE and length. STRUCT and UNION accept named child TYPE arguments.

Example: SELECT make_type('STRUCT', id := make_type('INTEGER')). Null names, invalid child values and invalid type parameters are rejected.
