# Aggregating a list

A list aggregate returns one value for each input list. Use a shortcut for a fixed operation or supply the operation name as the second argument.

```sql
SELECT list_sum([1, NULL, 3]) AS total,
       list_avg([1, NULL, 3]) AS average,
       list_aggregate(['red', NULL, 'blue'], 'string_agg', ' / ') AS labels;
```

The results are 4, 2 and `red / blue`. The named form also accepts `list_aggr`, `array_aggregate` and `array_aggr`.

| Shortcuts | Result |
| --- | --- |
| `list_sum`, `list_avg`, `list_min`, `list_max`, `list_count` | Sum, mean, extrema or non-null count |
| `list_first`, `list_last`, `list_any_value` | First, last or first non-null element |
| `list_bool_and`, `list_bool_or` | Boolean reduction |
| `list_string_agg` | Comma-separated text |
| `list_product` | Product of non-null values |
| `list_var_pop`, `list_var_samp`, `list_stddev_pop`, `list_stddev_samp` | Population or sample variance and standard deviation |

Null input lists return null. First and last preserve null elements. Counts return zero for empty lists. Sample variance and standard deviation need at least two non-null values. Only string aggregation accepts a separator.

## Typed numeric totals and averages

For a list or fixed array with a known numeric element type, the engine binds the
storage declaration before reading any rows. The shortcuts and literal names such as
`array_aggr(samples, 'mean')` follow the same rules.

| Element type | Sum | Average |
| --- | --- | --- |
| Boolean, signed integers through HUGEINT, unsigned integers through UBIGINT | HUGEINT | DOUBLE |
| UHUGEINT, BIGNUM | BIGNUM | DOUBLE |
| DECIMAL(p,s) | DECIMAL(38,s) | DOUBLE |
| FLOAT, DOUBLE | DOUBLE | DOUBLE |

```sql
CREATE TABLE devices(samples INTEGER[3]);
CREATE TABLE totals AS
SELECT list_sum(samples) AS total, list_avg(samples) AS mean_value FROM devices;
```

Even when `devices` is empty, `totals` has columns of type `HUGEINT` and
`DOUBLE`. A null list, an empty list or a list of only nulls yields SQL null
for both reductions. Other lists ignore null elements in the total and divisor.
As with [grouped reductions](ReductionSchemas.md), the CLR value exposed by
a direct query can be a decimal even when the stored column is HUGEINT or
DOUBLE. Materializing the result applies the destination conversion. Use an
explicit decimal cast for a mean that needs a fixed scale.
When the operation name is not a literal, the result is declared
[`VARIANT`](CollectionDeclarations.md#aggregate-names-that-vary-by-row). When the
element type is unknown, the engine keeps the general evaluator and infers the
result from observed values, except for operations with a fixed result such as
`count` and `string_agg`.
