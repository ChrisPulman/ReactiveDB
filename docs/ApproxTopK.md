# Approximate top values

`approx_top_k(value, k)` estimates the most frequent non-null values in a group, returning at most `k` values in descending estimated frequency order. `k` must be an integer from 1 through 999999. Empty and all-null inputs return null.

```sql
SELECT category, approx_top_k(product_id, 10) AS popular_products
FROM orders
GROUP BY category;
```

The aggregate uses Filtered Space-Saving with up to `3 * k` candidates per group. For equal estimated frequencies, the value that first reached that frequency wins the tie. Use an exact grouped count when you need exact rankings. Keep `k` consistent within each group. The first non-null observation sets that group's limit.

The list forms ignore null elements and return null for an empty, all-null or null list.

```sql
SELECT list_approx_top_k([1, 2, 1, NULL, 3], 2),
       list_aggregate([1, 2, 1, NULL, 3], 'approx_top_k', 2);
```

The typed async stream extension returns `ValueTask<IReadOnlyList<T>?>` and reads the stream once.

```csharp
using ReactiveDB;

int?[] values = [1, 2, 1, null, 3];
IReadOnlyList<int?>? popular = await values.ToAsyncEnumerable()
    .ApproxTopKAsync(2, CancellationToken.None);
```

The extension uses the default .NET equality comparer for the stream element type. SQL compares nested lists by content and normalizes numeric keys across storage types.
