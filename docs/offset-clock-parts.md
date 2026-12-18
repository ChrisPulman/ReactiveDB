# Offset clock fields

`date_part(part, TIMETZ)` and `extract(part FROM TIMETZ)` read the stored local clock without converting it to UTC. `hours`, `minutes` and `seconds` return whole components. `milliseconds` and `microseconds` include the whole second within the minute, truncating finer precision.

`timezone` returns signed seconds east of UTC. `timezone_hour` and `timezone_minute` return signed hour and minute components; offset seconds do not round either component. For example, `-07:30:45` yields `-27045`, `-7` and `-30` respectively. Clock field aliases match the existing time field aliases.

```sql
SELECT date_part('timezone', TIMETZ '18:19:16.210987-07:30:45'); -- -27045
SELECT extract(microseconds FROM TIMETZ '18:19:16.210987-07:30:45'); -- 16210987
```

Null fields or values produce null. `epoch` returns local seconds since midnight, including fractional seconds. Calendar fields and truncation are unavailable for offset clocks. End of day preserves hour 24.
