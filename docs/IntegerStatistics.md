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

Eligible direct SQL table scans can use the integer batch statistics path for grouped and global aggregates over stored `TINYINT`, `SMALLINT`, `INTEGER`, `UTINYINT`, `USMALLINT` and `UINTEGER` columns. The dispersion functions include `VAR_POP`, `VARIANCE_POP`, `VAR_SAMP`, `VAR_SAMPLE`, `VARIANCE`, `STDDEV_POP`, `STDDEV_SAMP`, `STDDEV` and `SEM`. Paired functions include `COVAR_POP`, `COVAR_SAMP`, `CORR` and the `REGR_` count, averages, centered sums, slope, intercept and R-squared functions. Supported `WHERE` predicates and aggregate-local `FILTER` predicates can restrict their inputs.

```sql
SELECT VAR_POP(temperature) AS temperature_variance,
       STDDEV_SAMP(temperature) AS sample_deviation,
       COVAR_POP(watts, temperature) AS covariance,
       REGR_COUNT(watts, temperature) AS pairs,
       REGR_SLOPE(watts, temperature) FILTER (WHERE watts > 0) AS power_slope
FROM sensor_readings
WHERE active = 1;
```

Here `temperature`, `watts` and `active` are supported stored integer columns. SQL paired functions take the response first and predictor second, so `REGR_SLOPE(watts, temperature)` models watts as a function of temperature. Each paired aggregate excludes rows with null in either argument. An aggregate filter applies after `WHERE` and has its own selection. The SQL kernels widen products to 128 bits before summation, including squares of unsigned values above 3,037,000,499. Exact integer totals feed the batch calculations, while the reported statistical values are floating point.

SQL preserves its existing result semantics. `REGR_COUNT` returns `UINTEGER` and checks conversion of the pair count, whereas `IntegerRegression.Count` is a `long`. Empty paired input produces zero for `REGR_COUNT` and null for the other paired statistics. For nonempty input with a constant predictor, SQL `REGR_SLOPE` returns `NaN` while `REGR_INTERCEPT` and `REGR_R2` are null. SQL `CORR` returns `NaN` when either input is constant. The public `IntegerRegression` properties instead return null for undefined slope and correlation. Sample statistics still require at least two values or pairs.

Each query rents its own accumulator buffer and clears it before returning it to the pool. Grouped queries share one set of exact totals per group and distinct argument layout across batches. A group with no valid pairs still appears with zero for `REGR_COUNT`. Local filters affect only the corresponding aggregates. The plan label ends in `grouped aggregate` for eligible grouped queries.

```sql
SELECT sensor, VAR_POP(reading), REGR_SLOPE(reading, tick) FILTER (WHERE tick > 0)
FROM telemetry GROUP BY sensor;
```

### Arithmetic arguments

A supported binary expression can supply either coordinate or both when its
result is an integer of at most 32 bits. For example, these aggregates use the
same translated tick values for both regressions within the same filter.

```sql
SELECT sensor,
       VAR_POP(reading - 10) AS spread,
       REGR_SLOPE(reading * 2, tick + 1) FILTER (WHERE active = 1) AS slope,
       REGR_COUNT(reading * 2, tick + 1) FILTER (WHERE active = 1) AS pairs
FROM telemetry
WHERE tick >= 0
GROUP BY sensor;
```

`WHERE` selects the input rows before each aggregate-local `FILTER` applies.
Overflow in a rejected argument stays unobserved. Both arguments of a selected
pair are evaluated before incomplete pairs are discarded. `EXPLAIN` includes
`computed input` for this path. The arithmetic result type controls eligibility,
so adding an integer to a `UINTEGER` promotes to `BIGINT` and uses row execution.

For dispersion and regression, `DISTINCT`, unsupported expressions, wider integer and floating-point inputs retain the row engine. [Weighted averages](WeightedAverage.md) use a separate compensated batch reducer. A query containing an unsupported aggregate shape can also fall back. Use `EXPLAIN` to check the actual plan. An eligible unfiltered aggregate uses the existing `scan, aggregate` label, and an eligible query with both `WHERE` and aggregate `FILTER` uses `scan, filter, aggregate filter, aggregate`.

## Grouped SQL measurements

`SqlIntegerStatisticsBenchmarks` loads 8,192 integer samples split equally between
two sensors. The benchmark runs direct inputs and translated coordinates. The grouped query computes population and sample variance, covariance,
correlation and slope, then selects one group with `HAVING`. Setup checks the
results on the row, scalar batch and vector batch paths.

Each cell shows mean elapsed time and allocated memory per grouped query.

| Windows x64 Release | Inputs | Row engine | Scalar batch | Vector batch |
| --- | --- | ---: | ---: | ---: |
| .NET 10 | Direct | 2.462 ms / 58.64 KB | 1.932 ms / 60.43 KB | 1.969 ms / 60.35 KB |
| .NET 11 | Direct | 2.599 ms / 58.69 KB | 1.808 ms / 60.10 KB | 1.761 ms / 60.19 KB |
| .NET 10 | Computed | 4.397 ms / 1,219.76 KB | 2.103 ms / 72.08 KB | 2.121 ms / 71.50 KB |
| .NET 11 | Computed | 4.482 ms / 1,219.70 KB | 2.028 ms / 70.03 KB | 2.304 ms / 71.64 KB |

These local BenchmarkDotNet in-process runs used five warmups and 15 measured
iterations while other verification jobs were active. Direct inputs used slightly
more memory on the batch paths. With arithmetic arguments both batch paths cut
allocations by about 94%. Measure again for higher key cardinalities and on the
target device before setting performance budgets.
