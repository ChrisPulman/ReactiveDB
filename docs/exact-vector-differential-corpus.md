# Exact vector differential corpus

The differential test uses two-dimensional vectors in insertion order: `(1, 0)`,
`(0, 1)`, `(-1, 0)`, `(0, -1)`, a second `(1, 0)`,
`(float.MaxValue, 0)`, `(-float.MaxValue, 0)`, `(float.Epsilon, 0)`,
and `(-float.Epsilon, 0)`. Queries are `(1, 0)`, `(0, 1)`,
`(float.MaxValue, 0)`, and `(float.Epsilon, 0)`. The corpus contains no zero
vector, so cosine distance is defined for every pair.

For each metric, the test independently computes all distances in double precision,
sorts by distance and insertion order, and compares the first 1, 2, 9, and 20
results. It repeats this with all keys and only even keys. Negative dot product
is the inner-product distance; cosine distance is one minus the normalized dot
product. The existing validation tests cover invalid limits and cancellation.
