# Integer statistics

`IntegerStatisticsExtensions` measures signed 32-bit integer batches and computes paired linear regression. These APIs are available in the `ReactiveDB` namespace. They operate on batches supplied by the caller and do not add SQL functions or change existing SQL reductions.

`IntegerBatch.MeasureIntegers(token)` returns `IntegerMoments`. Its `Count` counts non-null logical lanes. `Sum` and `SumSquares` are exact `Int128` totals. `Mean`, `PopulationVariance`, `SampleVariance`, `PopulationStandardDeviation` and `SampleStandardDeviation` are nullable `double` results. For a count `n`, population variance divides the centered sum of squares by `n`, and sample variance divides it by `n - 1`. Standard deviations are the square roots of the corresponding variances. Derived floating-point values can round even though the integer totals are exact.

`x.RegressIntegers(y, token)` returns `IntegerRegression` with `X` as predictor and `Y` as response. `X` and `Y` contain moments for the retained pairs, `Count` is the pair count, and `SumProducts` is the exact `Int128` sum of paired products. Nullable `double` properties expose population and sample covariance, Pearson `Correlation`, response-on-predictor `Slope`, `Intercept` and `RSquared`. Covariance divides the centered cross-product by `n` for the population and by `n - 1` for the sample. Slope is centered cross-product divided by the predictor's centered sum of squares. Intercept is the response mean minus slope times predictor mean.

For large sensor offsets, the implementation centers integer totals before converting to floating point. It computes the intercept directly from exact totals to avoid subtracting two large rounded values. Reading the intercept for more than 65,536 pairs uses `BigInteger` and can allocate. Accumulating pairs does not require per-row heap allocations.

## Async streams and merge

`MeasureIntegersAsync(token)` accepts `IAsyncEnumerable<IntegerBatch>` or `IAsyncEnumerable<ReadOnlyMemory<int>>` and returns `ValueTask<IntegerMoments>`. The memory form contains non-null integers. `RegressIntegersAsync(token)` accepts `IAsyncEnumerable<(IntegerBatch X, IntegerBatch Y)>` and returns `ValueTask<IntegerRegression>`. Both process the stream until completion or cancellation.

`Merge` combines two moments or two regressions from independent partitions. Use `default(IntegerMoments)` or `default(IntegerRegression)` for an empty starting value. Exact totals and counts are checked during merging and an overflow raises `OverflowException`. Merge preserves the contributions of both inputs, so avoid merging overlapping partitions unless repeated observations are intended.

This example treats temperature as tenths of a degree and power as watts. It measures a stream of temperature batches, combines separately measured partitions and calculates a paired regression. The arrays remain stable while each operation consumes them.

    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using ReactiveDB;

    public static class SensorStatisticsExample
    {
        public static async Task PrintAsync(CancellationToken token)
        {
            IntegerMoments streamed = await Temperatures().MeasureIntegersAsync(token);

            var first = new IntegerBatch(new int[] { 180, 190 }, null, null);
            var second = new IntegerBatch(new int[] { 200, 210 }, null, null);
            IntegerMoments merged = first.MeasureIntegers(token).Merge(second.MeasureIntegers(token));

            IntegerRegression fit = await SensorPairs().RegressIntegersAsync(token);
            Console.WriteLine($"Stream mean {streamed.Mean}, merged mean {merged.Mean}");
            Console.WriteLine($"Power slope {fit.Slope}, intercept {fit.Intercept}");
        }

        private static async IAsyncEnumerable<ReadOnlyMemory<int>> Temperatures()
        {
            yield return new int[] { 180, 190 };
            await Task.Yield();
            yield return new int[] { 200, 210 };
        }

        private static async IAsyncEnumerable<(IntegerBatch X, IntegerBatch Y)> SensorPairs()
        {
            var temperature = new IntegerBatch(new int[] { 180, 190, 200 }, null, null);
            var power = new IntegerBatch(new int[] { 30, 40, 50 }, null, null);
            yield return (temperature, power);
            await Task.CompletedTask;
        }
    }

## Nulls, selections and boundaries

`IntegerBatch` borrows its values and optional validity and selection buffers. Keep them stable until processing finishes. A validity bit identifies whether its physical value is non-null. A selection maps logical lanes to physical indices and can repeat an index, in which case each occurrence contributes. A present empty selection contributes no lanes.

Regression pairs the two batches by logical lane after each selection is applied. Their logical `Count` values must match or the operation throws `ArgumentException`. A pair is excluded if either lane is null. Individual moments count only retained non-null lanes, and regression moments count only retained pairs. Cancellation is observed by the synchronous and asynchronous methods, including a token canceled before processing starts.

Empty input has zero exact totals and null derived results. Sample variance, sample standard deviation and sample covariance require at least two observations or pairs. A constant predictor makes slope, intercept and `RSquared` null. With a varying predictor and constant response, slope is zero, intercept is the response mean and `RSquared` is one. Correlation is null when either variable is constant. Use the population or sample property that matches the question being measured.

## SQL aggregate scans

Eligible direct SQL table scans can use the integer batch statistics path for ungrouped aggregates over stored `TINYINT`, `SMALLINT`, `INTEGER`, `UTINYINT` and `USMALLINT` columns. The dispersion functions include `VAR_POP`, `VARIANCE_POP`, `VAR_SAMP`, `VAR_SAMPLE`, `VARIANCE`, `STDDEV_POP`, `STDDEV_SAMP`, `STDDEV` and `SEM`. Paired functions include `COVAR_POP`, `COVAR_SAMP`, `CORR` and the `REGR_` count, averages, centered sums, slope, intercept and R-squared functions. Supported `WHERE` predicates and aggregate-local `FILTER` predicates can restrict their inputs.

```sql
SELECT VAR_POP(temperature) AS temperature_variance,
       STDDEV_SAMP(temperature) AS sample_deviation,
       COVAR_POP(watts, temperature) AS covariance,
       REGR_COUNT(watts, temperature) AS pairs,
       REGR_SLOPE(watts, temperature) FILTER (WHERE watts > 0) AS power_slope
FROM sensor_readings
WHERE active = 1;
```

Here `temperature`, `watts` and `active` are supported stored integer columns. SQL paired functions take the response first and predictor second, so `REGR_SLOPE(watts, temperature)` models watts as a function of temperature. Each paired aggregate excludes rows with null in either argument. An aggregate filter applies after `WHERE` and has its own selection. Exact integer totals feed the batch calculations, while the reported statistical values are floating point.

SQL preserves its existing result semantics. `REGR_COUNT` returns `UINTEGER` and checks conversion of the pair count, whereas `IntegerRegression.Count` is a `long`. Empty paired input produces zero for `REGR_COUNT` and null for the other paired statistics. For nonempty input with a constant predictor, SQL `REGR_SLOPE` returns `NaN` while `REGR_INTERCEPT` and `REGR_R2` are null. SQL `CORR` returns `NaN` when either input is constant. The public `IntegerRegression` properties instead return null for undefined slope and correlation. Sample statistics still require at least two values or pairs.

This optimization covers supported direct-column, ungrouped shapes. Grouped, weighted, `DISTINCT`, computed-argument, wider integer and floating-point statistics retain the row engine. A query containing an unsupported aggregate shape can also fall back. Use `EXPLAIN` to check the actual plan. An eligible unfiltered aggregate uses the existing `scan, aggregate` label, and an eligible query with both `WHERE` and aggregate `FILTER` uses `scan, filter, aggregate filter, aggregate`.
