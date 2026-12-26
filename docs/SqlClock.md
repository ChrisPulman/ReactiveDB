# SQL transaction clock

Use `CURRENT_TIMESTAMP` or `now()` to record the start of a write transaction. All statements executed on the same `DatabaseTransaction` see the same UTC instant. A snapshot query captures its clock when the SQL is bound. Repeating enumeration of the same query keeps that instant.

| SQL expression | .NET value |
| --- | --- |
| `CURRENT_DATE`, `today()` | `DateOnly` |
| `CURRENT_TIME`, `LOCALTIME`, `get_current_time()` | `TimeOnly` |
| `CURRENT_TIMESTAMP`, `LOCALTIMESTAMP`, `now()`, `transaction_timestamp()`, `get_current_timestamp()` | `DateTime` |

Dates, times and `LOCALTIMESTAMP` follow the `TimeZone` [session setting](SessionSettings.md#time-zone), which defaults to UTC. `now()` and `CURRENT_TIMESTAMP` return the UTC instant. The time-of-day result carries no offset.

```sql
CREATE TABLE events (id INTEGER PRIMARY KEY, stamp TIMESTAMP);
INSERT INTO events VALUES (1, now()) RETURNING id, stamp;
SELECT id, stamp FROM events WHERE stamp <= CURRENT_TIMESTAMP;
```

Execute each statement separately. To share a clock across statements, call the SQL methods on the transaction passed to `Database.WriteAsync`.
