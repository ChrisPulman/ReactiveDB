# Arrow IPC temporal values

Arrow IPC temporal fields map to CLR values as follows:

| Arrow type | Read as | Written from |
| --- | --- | --- |
| date32, date64 | `DateOnly` | `DateOnly` as date32 |
| time32, time64 | `TimeOnly` | `TimeOnly` as time64 nanoseconds |
| timestamp without a timezone | `DateTime` with `Kind` `Unspecified` | `DateTime` with `Kind` `Unspecified` as timestamp microseconds without a timezone |
| timestamp with a nonempty timezone | `DateTimeOffset` at UTC | `DateTimeOffset` as timestamp microseconds with timezone `UTC` |
| duration | `TimeSpan` | `TimeSpan` as duration microseconds |

Date64 values must represent whole days. The reader supports the Arrow temporal units for each type, but conversion must be exact and within the corresponding CLR range. In particular, nanosecond values with a remainder smaller than one CLR tick are rejected. Invalid or out-of-range input raises `FormatException`.

Timestamp timezone metadata determines whether the result is a `DateTime` or `DateTimeOffset`; a nonempty timezone produces a UTC `DateTimeOffset`. The original timezone name and offset are not preserved in that value.

Writing a timestamp or duration requires exact microsecond precision. A value with sub-microsecond ticks is rejected with `ArgumentException`, as is a `DateTime` whose `Kind` is not `Unspecified`. `TimeOnly` uses nanoseconds on write and therefore retains its CLR tick precision.

When temporal unit metadata is omitted, Arrow defaults apply: date uses milliseconds, time and duration use milliseconds, and timestamp uses seconds.
