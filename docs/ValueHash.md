# Value hashes

`hash(value, ...)` returns a `UBIGINT` for one or more values of any type. The result is the same in every process, on every platform and on every target. Values that form one group have the same hash: `1`, `1.0` and `1::DOUBLE`, both zeros, all NaN values, and text that is equal under an explicit collation. `NULL` has its own hash. The order of the arguments matters.

```sql
SELECT hash(1) = hash(1.0) AS numbers, hash(1, 2) = hash(2, 1) AS reordered;
-- true, false
```

This is version 1 of the algorithm. It is not a cryptographic hash. ReactiveDB does not store these values in its files. An application that stores them should also store the version, because a later version can return other values.
