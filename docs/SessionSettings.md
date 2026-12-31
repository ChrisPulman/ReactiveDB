# Session settings

Settings belong to one `Database` or `DatabaseFile` handle. They are not stored in the file.

```sql
SET memory_limit = '128MB';
SET SESSION TimeZone TO 'Europe/Paris';
SELECT current_setting('memory_limit'), current_setting('TimeZone');
SELECT name, value, default_value FROM reactivedb_settings();
RESET SESSION TimeZone;
RESET memory_limit;
```

`SESSION` is optional and has no other effect. `GLOBAL` raises a format error, because no process-wide defaults exist. A value is a bare word, a literal or a constant expression. The engine evaluates it once and validates it before it publishes the change. After an error, the previous value stays in effect. An unknown name is an error.

## Byte sizes

`memory_limit` is an alias of `query_memory_bytes`. Both settings and `query_spill_bytes` accept a number of bytes or a quoted size. `KB`, `MB`, `GB` and `TB` are powers of 1000. `KiB`, `MiB`, `GiB` and `TiB` are powers of 1024. `current_setting` returns bytes as a `BIGINT`, so `'128MB'` reads as `128000000`. Negative and zero sizes are errors. The default of `memory_limit` is `9223372036854775807`. See [Buffer limits](BufferLimits.md) for the operators that use the budget. A database can also [share one memory budget](PagedDatabase.md#one-budget-for-statements-subscriptions-and-page-caches) with other databases and page caches. The lower limit then applies, and `current_setting` still returns the session setting.

## Aggregate workers

`aggregate_workers` accepts an integer from 1 to 16. The default is 1. A larger value lets an eligible global integer aggregate over one table use several workers. See [parallel reduction](vectorized-execution.md#parallel-reduction).

## Time zone

`TimeZone` accepts an IANA name in any case, and `current_setting` returns the canonical spelling. The default is `UTC`. The rules come from the embedded database, not from the operating system. Numeric offsets and unknown names are errors.

The zone applies to:

- casts between `TIMESTAMPTZ` and `DATE`, `TIME`, `TIMESTAMP` or text. An explicit offset in the text takes priority.
- casts from `TIME` to `TIMETZ`, which use the offset at the start of the statement.
- `CURRENT_DATE`, `CURRENT_TIME`, `LOCALTIME`, `LOCALTIMESTAMP` and their aliases.
- date parts, labels, truncation, `time_bucket` without a zone, `strftime`, `strptime` format lists, `make_timestamptz` without a zone, `age` and series.
- the text of instants in text functions and in nested values.

`epoch` and comparisons between instants do not depend on the zone. `now()` stays a UTC `DateTime`. SQL treats it as an instant, so a cast to `TIMESTAMP` or storage in a `TIMESTAMP` column gives the local time.

Months and days in an interval follow the local calendar. Hours and smaller units are elapsed time. `date_diff` and `date_sub` count days and larger units on the local calendar, and clock units as elapsed time.

A repeated local time uses the later occurrence. A skipped local time uses the offset before the transition. Truncation keeps the offset of its input when that offset is still valid.

The `timezone`, `timezone_hour` and `timezone_minute` parts of an instant return its offset. In `strftime`, `%z` writes the offset, and `%Z` writes the zone name. `%Z` is empty in UTC.

## Division and remainder

`ieee_floating_point_ops` defaults to `true`. Ordinary `/` produces signed infinity or NaN for a zero divisor. Set it to `false` for a division-by-zero error instead. This also affects floating operands of `//`, `divide`, `%` and `mod`, and the floating functions `fdiv` and `fmod`.

`integer_division` defaults to `false`. When enabled, numeric `/` binds as `//`, including its result type and zero rules. Two integers truncate toward zero. Fractional operands still give a floating quotient. Interval scaling is unchanged. Both switches accept `TRUE` and `FALSE`, including quoted values, without regard to case.

`arithmetic_profile` defaults to `legacy`, preserving the existing null results for `5 // 0` and `5 % 0`. In `v1`, zero divisors raise errors for all `//` and `divide` calls and for exact `%` and `mod`. Floating remainders still follow the IEEE switch. Nulls propagate in every mode. `TRY` turns arithmetic errors into nulls and leaves binding errors visible.

```sql
SET ieee_floating_point_ops = FALSE;
SET SESSION integer_division TO TRUE;
SET arithmetic_profile = 'v1';
RESET arithmetic_profile;
```

## When a change takes effect

Stored `DEFAULT`, `CHECK` and generated column expressions use the default arithmetic settings so that recovery gives the same behavior.

| Object | Zone and limits in use |
| --- | --- |
| Bound query | The values at binding, also for later enumeration |
| Prepared statement | The values at `EXECUTE` |
| View | The values of the query that reads the view |
| Open transaction | The values at the start of each statement. The transaction clock does not change |
| Rollback | Keeps the new setting |
| Older snapshot of the handle | The current values of the handle |

`DEFAULT` literals and `CHECK` expressions always use UTC, because they must give the same result when a file is opened again. Put an offset in such literals to make the meaning clear. Stored instants do not depend on the zone of the session that wrote or reads them.
