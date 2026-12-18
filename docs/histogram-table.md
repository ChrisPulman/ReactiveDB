# Histogram table functions

`histogram_values(source,column[,bin_count[,technique]])` returns `bin` and `count`. `histogram` also returns `bar`.

The source is resolved in the current query scope. Null observations are ignored; empty sources return no rows. Boundaries retain their values and use the shared right-closed histogram aggregate. The default bin count is ten; positive counts up to one million are accepted. Techniques are `auto`, `sample`, `equi-height`, `equi-width`, and `equi-width-nice`.

```sql
WITH measurements AS (SELECT i FROM range(1,5) r(i))
SELECT * FROM histogram_values(measurements,i,2,'equi-width');
```

Width techniques use the shared equal-width boundary generator. Height techniques select observed quantiles. Sample and categorical auto techniques reuse the top-k frequency sketch and exact category counters, including the catch-all bucket. Bars are capped at eighty characters. Source and column arguments accept simple identifiers or single-quoted identifiers.
