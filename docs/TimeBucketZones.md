# Time buckets in named zones

Use an IANA name as the third argument to group timestamped readings by the local clock.

```sql
SELECT time_bucket(INTERVAL '1 day',
                   TIMESTAMPTZ '2024-03-10 19:00:00+00',
                   'America/New_York') AS local_midnight;
```

This returns `2024-03-10 05:00:00+00:00`. Midnight was still on standard time. Applying the afternoon offset to midnight would produce an error of one hour.

ReactiveDB uses its embedded IANA rules. Calendar month grids start at local midnight on January 1, 2000. Fixed-width grids start at local midnight on Monday, January 3, 2000. A repeated boundary uses the later occurrence. A skipped boundary uses the offset before the transition. The returned timestamp represents the resulting UTC instant.

A null argument yields null. Unknown names and timestamps without a zone raise `FormatException`. An infinite timestamp keeps its sign.
