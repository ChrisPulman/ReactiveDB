# Calendar RANGE frames

Date and timestamp ordering keys accept constant nonnegative `INTERVAL` offsets:

```sql
SELECT d, SUM(v) OVER (
    ORDER BY d
    RANGE BETWEEN INTERVAL 1 MONTH PRECEDING AND INTERVAL '1 day' FOLLOWING
) AS total
FROM observations;
```

Months use calendar arithmetic, clipping to the last valid day of the target
month. Days and microseconds are then applied independently. Bounds are inclusive;
equal ordering keys share the frame. Descending order reverses the direction of
PRECEDING and FOLLOWING. NULL keys share a peer frame and are excluded from finite
frames around non-NULL keys. Existing exclusions and partition boundaries apply.

`RANGE INTERVAL 1 DAY PRECEDING` abbreviates a frame ending at CURRENT ROW.
Quoted compound intervals and quoted quantities with unit keywords are accepted.
An interval frame requires exactly one date or timestamp ordering expression.
ROWS/GROUPS interval offsets, dynamic offsets, malformed literals and negative
interval distances are rejected.
