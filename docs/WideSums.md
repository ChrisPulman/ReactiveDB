# Wide sums and averages

SUM of HUGEINT values fails only when the final sum is outside the `HUGEINT` range. Partial sums can leave the range in any input order. AVG returns a double and preserves fractional averages. Ordinary numeric inputs retain decimal SUM and AVG results.

Grouped queries, list aggregates and window frames share this behavior. Sliding frames subtract expired values. Excluded frames merge disjoint numeric states.

The same rule applies to decimals with up to 38 digits. AVG of values at the ends of their range returns a double. SUM of `DOUBLE` values returns infinity when the sum is outside the `DOUBLE` range, and AVG still returns the finite mean.

Mixed fractional decimal and wide inputs produce a decimal sum when representable. A final sum outside the result type raises OverflowException. Empty and all-null aggregates return null. The accumulator stores numeric fields directly and allocates no objects per added or removed value.
