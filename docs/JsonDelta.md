# JSON deltas

JSON_DEEP_MERGE applies object patches recursively in order, preserving existing members for JSON null patch members. Arrays and scalars replace whole values. A SQL null patch returns SQL null; a SQL null initial document is ignored.

JSON_MERGE_PATCH_DIFF emits changed members and null deletions, comparing arrays as units. An assignment of JSON null cannot generally be reconstructed by a merge patch: use JSON_SET when that distinction matters. Parsing uses the standard bounded JSON depth and preserves numeric text precision. Duplicate object keys follow the JSON object parser contract and are rejected when materialized.
