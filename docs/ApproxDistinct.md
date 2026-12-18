# Approximate distinct counts

`approx_count_distinct(expr)` estimates the number of distinct non-null values in a group. Use `count(DISTINCT expr)` when an exact count is required.

```sql
SELECT category, approx_count_distinct(customer_id) AS estimated_customers
FROM orders
GROUP BY category;
```

Small groups retain up to 16 distinct hashes. Larger groups use HyperLogLog with 4,096 one-byte registers per group. A direct count over an unfiltered integer series can use its known cardinality. Empty and all-null inputs return zero.

The list forms skip null elements. A null list returns null.

```sql
SELECT list_approx_count_distinct([1, 1, 2, 3]),
       list_aggregate([1, 1, 2, 3], 'approx_count_distinct');
```

Use the same estimator on a typed async stream. Project the SQL values you want to count before calling the extension. It reads the stream once and returns a `ValueTask<long>`.

```csharp
using ReactiveDB;

int?[] customerIds = [10, 10, null, 11];
var estimate = await customerIds.ToAsyncEnumerable()
    .ApproxCountDistinctAsync(CancellationToken.None);
```
