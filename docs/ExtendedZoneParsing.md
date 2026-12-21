# Extended timezone parsing

`strptime` and `try_strptime` accept a numeric offset with `%z` or a named zone with `%Z`. A zone-qualified layout returns a UTC-adjusted `TIMESTAMP WITH TIME ZONE`. Without `%n`, the extended parser accepts signed astronomical years of four through six digits, including years outside the CLR calendar. Year `0000` is 1 BC and `-0043` is 44 BC.

```sql
SELECT strptime('12000-01-01 00:00 +02', '%Y-%m-%d %H:%M %z');
-- UTC instant 11999-12-31 22:00
SELECT strptime('-0043-01-01 12:00 UTC', '%Y-%m-%d %H:%M %Z');
-- UTC instant -0043-01-01 12:00
```

For `%z`, use signed `HH`, `HHMM` or `HH:MM`. Hours must be below 24 and minutes below 60. The parsed offset is subtracted from the local wall clock. `%Z` resolves supported IANA names and aliases from the embedded timezone data, independently of the host timezone database. Names such as `UTC` and `America/New_York` are supported. Only one timezone directive is allowed in a layout.

The finite timestamp range uses signed 64-bit microseconds from the Unix epoch, excluding the minimum and maximum counts reserved for infinities. The offset is applied before that finite-range check. A wall clock just outside the range can therefore succeed when its offset brings the UTC instant into range, while an otherwise valid wall clock can fail if its offset moves the instant out of range. Ordinary representable instants may use a `DateTimeOffset` carrier, and extended instants use the extended temporal representation. Both are UTC-adjusted SQL instants.

For named zones, local offsets follow the embedded zone rules. A repeated local time selects the later occurrence. A skipped local time is rejected by these parsing functions. This differs from the treatment of skipped times by the [`timezone` function](timezone.md).

## Calendar layouts

Ordinal day and ISO week layouts can be combined with a timezone directive. The resolved calendar date is adjusted to UTC in the same way.

```sql
SELECT strptime('2024-060 +01', '%Y-%j %z');
-- UTC instant 2024-02-28 23:00
SELECT strptime('2020-W53-5 UTC', '%G-W%V-%u %Z');
-- UTC instant 2021-01-01 00:00
SELECT strptime('12000-01-02 Sunday UTC', '%Y-%m-%d %A %Z');
```

`%j` is the day of year, while `%G`, `%V` and `%u` identify ISO week-year, week and weekday. An ISO week-year need not match the calendar year of the resulting date. For calendar weeks, `%U` starts weeks on Sunday and `%W` starts them on Monday. An omitted weekday defaults to the first day of the week, including Monday for ISO weeks. An ISO year on its own selects the Monday of week one. Days before the first week belong to week zero. The abbreviated (`%a`) or full (`%A`) English weekday must agree with an explicit date. A year adjacent to another numeric field uses four digits to avoid ambiguity. Delimit extended years from subsequent numeric directives.

Invalid dates, offsets, unknown zones, skipped local times and out-of-range instants return null from `try_strptime` and raise `FormatException` from `strptime`. Invalid layouts raise `FormatException` in both forms. If a format list contains a timezone layout, successful unzoned matches are promoted to UTC as well.

## Nanosecond layouts

A layout with `%n` preserves one through nine fractional digits and uses the separate signed 64-bit nanosecond range, excluding the two infinity markers. This is substantially narrower than the microsecond range. Timezone adjustment occurs before the nanosecond range check too. See [nanosecond timestamp parsing](NanosecondParsing.md) for placement rules and examples.
