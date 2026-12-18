# Managed envelope index

SpatialEnvelopeIndex<TKey> snapshots unique keyed finite closed envelopes into a packed binary bounding hierarchy. Search includes touching boundaries and returns stable MinX order (input order breaks ties). Duplicate keys fail; identical envelopes with distinct keys are retained. Empty input searches return no keys. Explicit cancellation tokens apply to construction and search.

This API returns envelope candidates, not geometry predicate results. Storage is managed and independent of SQL. Each search owns its result array. The benchmark compares materialized sparse queries against a direct scan.
