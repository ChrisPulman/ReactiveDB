# JSON deltas

JSON_DEEP_MERGE applies object patches recursively in order, preserving existing members for JSON null patch members. Arrays and scalars replace whole values. A JSON null root patch preserves the original value. A SQL null patch resets the result to SQL null; a later nonnull patch replaces it. An object patch replaces a nonobject base as a whole, including null members.

JSON_MERGE_PATCH_DIFF ignores a SQL null before document, returning the after document; a SQL null after document returns SQL null. It emits changed members and null deletions, comparing arrays as units. An assignment of JSON null cannot generally be reconstructed by a merge patch: use an explicit document replacement when that distinction matters. Parsing uses the standard bounded JSON depth and preserves numeric text precision. Duplicate object keys follow the JSON object parser contract and are rejected when materialized.
