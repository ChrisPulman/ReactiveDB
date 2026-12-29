# SQL DOUBLE MIN/MAX batch lowering

Global and grouped MIN and MAX over stored DOUBLE columns now use the batch aggregate path,
including COUNT, SUM and AVG alongside extrema and supported integer filters.
EXPLAIN reports `scan, aggregate` (or `scan, filter, aggregate`). With one INTEGER or BIGINT key it reports `grouped aggregate` in place of `aggregate`. Null keys form a separate group.

The dedicated extrema accumulator orders values as [SQL comparison](NumericKeys.md) does and
retains the original first value when keys compare equal, as signed zeros do. Adjacent doubles
are different values. NaN sorts after positive infinity, and the first NaN payload is retained.
Nulls are skipped; empty or all-null inputs produce null extrema. States persist across batch
boundaries.

The primitive DOUBLE vector reduction remains separate. SUM and AVG add decimal numbers.

`SqlDoubleExtremaTests` compares row, lowered scalar and lowered vector execution,
and checks extrema bits against SQL comparison directly. `SqlVectorizedBenchmarks`
includes the DOUBLE extrema query alongside its row-engine baseline.
