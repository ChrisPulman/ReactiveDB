# Finite vector rows

Parquet FINITE_VECTOR values materialize as immutable ordered arrays. Each present vector must have its declared positive length. Null elements, NaN, and infinity are rejected. Finite values retain their decoded representation, including signed zero and subnormal floating point values.

The constraints follow the [Apache logical type specification](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#finite-vectors).
