# Formatting SQL dates and timestamps

Use `strftime(value, format)` or `strftime(format, value)` with a DATE or TIMESTAMP. DATE values use midnight. A null argument produces SQL null. Names and month labels use invariant English. Format strings can vary by row.

```sql
SELECT strftime(DATE '2021-01-01', '%G-W%V-%u');  -- 2020-W53-5
SELECT strftime('%Y-%m-%d', current_date);
SELECT strftime(TIMESTAMP '2024-02-29 15:05:03.123456', '%I:%M %p');  -- 03:05 PM
```

| Codes | Output |
| --- | --- |
| `%Y %y %m %d %j` | Year, two-digit year, month, day of month, day of year |
| `%a %A %b %h %B` | Short and full weekday, short month (two aliases), full month |
| `%w %u` | Sunday-based weekday starting at 0 and ISO weekday starting at 1 |
| `%U %W` | Week starting on Sunday or Monday, with week 00 before the first start day |
| `%G %V` | ISO week-year and week number |
| `%H %I %M %S %p` | 24-hour clock, 12-hour clock, minute, second and AM/PM |
| `%g %f %n` | Fractional seconds at three, six or nine digits, limited by the input precision |
| `%x %X %T %c` | ISO date, time (two aliases), or combined date and time |
| `%z %Z` | Fixed +00 offset and empty zone name for unzoned values |
| `%%` | Literal percent sign |

Use `%-` to omit zero padding with d, m, y, H, I, M, S or j. Unsupported and incomplete codes raise `FormatException`.
