# Calendar age

age(first,second) subtracts two dates or timestamps and returns an Interval with signed calendar months, days and elapsed microseconds.

The calculation borrows days using the earlier date's month length. For example, age(DATE '2024-03-31', DATE '2024-02-29') is one month and two days. Reversing arguments negates every component.

Dates promote to midnight. Timestamp kinds do not trigger timezone conversion. Submicrosecond ticks are truncated. Null inputs return null and time-only or noncalendar operands raise FormatException.

This overload requires two arguments.
