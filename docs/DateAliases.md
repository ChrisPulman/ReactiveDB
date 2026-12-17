# Temporal field aliases

DATE_PART, EXTRACT and DATE_TRUNC accept these case-insensitive alternatives to the existing canonical field names.

| Field | Additional aliases |
| --- | --- |
| year | y, yr, yrs |
| month | mon, mons |
| day | d, dayofmonth |
| hour | h, hr, hrs |
| minute | m, min, mins |
| second | s, sec, secs |
| millisecond | msec, msecs, msecond, mseconds |
| microsecond | usec, usecs, usecond, useconds |

The singular and plural canonical names remain supported. MS and US remain available. M means minute. Alias names preserve the canonical field's type restrictions and null behavior.
