# SQL DOUBLE MIN/MAX batch lowering

Global and grouped MIN and MAX over stored DOUBLE columns now use the batch aggregate path,
including COUNT, SUM and AVG alongside extrema and supported integer filters.
EXPLAIN reports `scan, aggregate` (or `scan, filter, aggregate`). With one INTEGER or BIGINT key it reports `grouped aggregate` in place of `aggregate`. Null keys form a separate group.

The dedicated extrema accumulator normalizes finite values in the decimal range
once per input and retains the original first value when keys compare equal.
This includes distinct adjacent doubles that compare equal under SQL decimal
normalization, tiny values that normalize to zero, and signed zeros. NaN sorts
after positive infinity, and the first NaN payload is retained. Nulls are skipped;
empty or all-null inputs produce null extrema. States persist across batch boundaries.

Decimal comparison runs in logical order within each selected batch; it cannot be
replaced by raw floating SIMD MIN/MAX without changing SQL equality semantics.
The primitive DOUBLE vector reduction remains separate. SUM/AVG retain their
existing decimal accumulation and overflow behavior.

`SqlDoubleExtremaTests` compares row, lowered scalar and lowered vector execution,
and checks extrema bits against SQL comparison directly. `SqlVectorizedBenchmarks`
includes the DOUBLE extrema query alongside its row-engine baseline.
