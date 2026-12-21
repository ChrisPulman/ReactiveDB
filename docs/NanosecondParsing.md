# Nanosecond timestamp parsing

`strptime` and `try_strptime` preserve all one through nine digits read by `%n`. Fractions are decimal seconds: `.1` means 100,000,000 nanoseconds. A single `%n` may precede or follow the timezone directive in a timezone layout; unzoned layouts require it last.

```sql
SELECT strptime('1970-01-01 02:30:00.123456789 +0230', '%c.%n %z');
-- UTC epoch nanoseconds: 123456789
SELECT strptime('1970-01-01 +00.000000001', '%x %z.%n');
-- UTC epoch nanoseconds: 1
```

Numeric offsets accept signed `HH`, `HHMM` and `HH:MM` forms. Offset subtraction uses exact integer nanoseconds. Zoned results use `NanosecondTimestamp` with `IsAdjustedToUtc = true` and declare `TIMESTAMP WITH TIME ZONE`. Format lists containing any timezone layout also promote successful unzoned nanosecond layouts to UTC.

Finite results must fit a signed 64-bit nanosecond count, excluding the minimum and maximum counts reserved for infinity. The range check runs after timezone adjustment, so wall clocks just beyond the finite range can normalize into it. More than nine digits, missing digits, invalid dates and invalid offsets return null for `try_strptime` and raise `FormatException` for `strptime`. Invalid layouts raise `FormatException` in both forms.

Zone-qualified layouts without `%n` also support extended years through `%z`
and `%Z`. They use the finite microsecond timestamp range, checked after
adjusting the local time to UTC. See [extended zone parsing](ExtendedZoneParsing.md)
for the supported layouts and zone behavior.
