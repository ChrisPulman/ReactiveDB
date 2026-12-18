# Profile a table or query

`SUMMARIZE` scans its input once and returns one row per column in projection order. Each enumeration starts a new scan. The first summary row becomes available after the input has been read.

```csharp
using ReactiveDB;

var snapshot = new Database().Current;
const string sql = "SUMMARIZE SELECT value FROM (VALUES (1), (3), (5), (NULL)) t(value)";
await foreach (var field in snapshot.QuerySql(sql, CancellationToken.None))
{
    Console.WriteLine($"{field["column_name"]}  {field["avg"]}  {field["null_percentage"]}% missing");
}
```

The example has four rows. Three values contribute to the mean of 3 and one missing value gives a null percentage of 25.

For an existing table, run `SUMMARIZE inventory` or `SUMMARIZE FROM inventory`. Use a derived table to select just the statistics you need.

```sql
SELECT column_name, column_type, null_percentage
FROM (SUMMARIZE inventory) s
WHERE null_percentage > 0
ORDER BY null_percentage DESC
```

| Field | Meaning |
| --- | --- |
| `column_name`, `column_type` | Projected name and SQL type |
| `min`, `max` | Smallest and largest non-null values |
| `approx_unique` | Estimated number of distinct non-null values |
| `avg` | Mean for numeric and temporal inputs |
| `std` | Sample standard deviation for at least two finite numeric observations |
| `q25`, `q50`, `q75` | [Approximate quartiles](ApproxQuantiles.md) for numeric and temporal inputs |
| `count` | Total rows, including nulls |
| `null_percentage` | Percentage of rows missing a value, rounded to two decimal places. Empty inputs return null for this field. |

Both counts are 64-bit integers. The percentage is a decimal. The other fields are text, with null for unavailable statistics. Cast the text before comparing statistics numerically. For example, use `CAST(avg AS DOUBLE)` for numeric columns.
