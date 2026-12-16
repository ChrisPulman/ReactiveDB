# Wide sums and averages

SUM of HUGEINT values accumulates in a checked Int128. AVG returns a double and preserves fractional averages. Ordinary numeric inputs retain decimal SUM and AVG results.

Grouped queries, list aggregates and window frames share this behavior. Sliding frames subtract expired values. Excluded frames merge disjoint numeric states.

Mixed fractional decimal and wide inputs produce a decimal sum when representable. Overflow raises OverflowException. Empty and all-null aggregates return null. The accumulator stores numeric fields directly and allocates no objects per added or removed value.
