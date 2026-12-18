# Nanosecond epoch conversion

`make_timestamp_ns(n)` accepts signed 64-bit nanoseconds. `epoch_ns(make_timestamp_ns(n))` returns exactly `n`, including negative sub-tick counts and both signed limits. Tick-aligned results retain the existing CLR DateTime projection; other results use NanosecondTimestamp without a microsecond intermediate.

Timestamp `epoch_ms` rounds to nearest milliseconds with ties away from zero. Timestamp `epoch_us` uses mathematical floor, including sub-tick values before the epoch. `epoch` retains fractional seconds as double. NULL propagates. Narrowing constructor input beyond signed 64-bit range raises FormatException; integral epoch output overflow raises OverflowException.
