# Dense rank alias

`RANK_DENSE()` is an alias for `DENSE_RANK()`. It numbers peer groups without gaps within each partition. Ordering, including explicit null placement, defines peers. With no ordering, every row in a partition is a peer. As with `DENSE_RANK()`, the window frame does not change the result, and the function takes no arguments.

```sql
SELECT RANK_DENSE() OVER (PARTITION BY team ORDER BY score DESC NULLS LAST) AS position
FROM scores;
```
