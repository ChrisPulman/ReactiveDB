# Cast result schemas

Direct CAST, TRY_CAST and :: projections retain their target SQL declaration even when the query returns no rows or every value is null. DESCRIBE and CREATE TABLE AS SELECT use this metadata. Decimal targets preserve precision and scale. Nested casts retain the outer target.

Computed expressions that surround a cast continue to use their own inferred result type. Derived table projections retain declarations when aliases refer directly to materialized cast columns. Reading a derived value does not repeat its conversion.
