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
