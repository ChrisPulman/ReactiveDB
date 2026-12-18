# Local clock functions

`current_localtime()` returns a `TimeOnly`; `current_localtimestamp()` returns a `DateTime`. Both functions take zero arguments and share the existing statement or transaction start with `LOCALTIME`, `LOCALTIMESTAMP`, and `now()`.

ReactiveDB supports UTC clock values. Local time means UTC here, independent of the operating system time zone; session time zone configuration is not supported. Local timestamp values use `DateTimeKind.Unspecified` to represent wall time without an offset; `now()` retains `DateTimeKind.Utc`. Use explicit `timezone` conversion to obtain another supported named zone.

```sql
SELECT current_localtime() AS time_of_day,
       current_localtimestamp() AS captured_at
FROM range(3);
```

Every row uses the same captured instant. Re-enumerating the same bound query also preserves that instant. Statements inside a write transaction share the transaction start. Supplying arguments, including `NULL`, raises a format error.
