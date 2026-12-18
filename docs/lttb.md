# Largest triangle sampling

`lttb(x, y, n [ORDER BY x])` collects finite numeric pairs, sorts by ascending
x, and returns a list of structs with fields x and y containing original values.
n must be a constant integer of at least three. DISTINCT and other orderings
are rejected. A pair containing NULL is skipped. Empty input returns an empty
list. When n is at least the valid pair count, every valid pair is returned.

The first and last sorted points are always retained. Equal x values retain
encounter order. Equal triangle areas select the first encountered candidate.
Repeated x coordinates remain distinct points. For a reproducible result,
provide a reproducible input order for ties.

Golden examples:

- (1,0), (2,0), (3,10), (4,0), (5,0), n=3 produces
  (1,0), (3,10), (5,0).
- (1,0), (2,0), (3,0), (4,0), (5,0), n=3 produces
  (1,0), (2,0), (5,0).
- (2,4), (NULL,9), (1,NULL), (1,3), (2,5), n=8 produces
  (1,3), (2,4), (2,5).

Triangle computations scale both axes independently to avoid overflow for
large finite coordinates. Coordinates are compared as doubles; original SQL
values are preserved in the output.
