# Offset time storage

SQL columns accept `TIMETZ` and `TIME WITH TIME ZONE`. Journal entries and checkpoints retain the local time to microsecond precision and the fixed UTC offset to second precision. Restoring a database revalidates these values against its stored column declaration.

`to_json` emits an offset time as an invariant JSON string. Extracting that string and casting it back to `TIMETZ` preserves both components.

```sql
CREATE TABLE clocks (id INTEGER PRIMARY KEY, value TIME WITH TIME ZONE);
INSERT INTO clocks VALUES (1, '12:34:56.123456+01:02:03');
SELECT value FROM clocks;
```
