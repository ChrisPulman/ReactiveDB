# JSON_STRUCTURE

JSON_STRUCTURE(document) returns a JSON schema describing nested objects and arrays. Array elements reconcile recursively; null values do not override known types, numeric types widen, and incompatible shapes become JSON. SQL NULL propagates and malformed JSON raises FormatException.
