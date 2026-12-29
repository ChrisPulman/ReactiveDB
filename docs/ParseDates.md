# Parsing dates and timestamps

strptime(text,format) parses invariant date or clock text to a timestamp. Supply a list of formats to try them in order. try_strptime returns null when valid layouts do not match the input. Null text or formats return null. Invalid layouts, argument types and empty format lists raise FormatException.

Supported fields include %Y/%y years, %m months, %d days, %H/%I hours, %M minutes, %S seconds, %p AM/PM, %a/%A weekdays, %b/%B/%h month names, %g milliseconds, %f microseconds and literal %%. Composite forms include %x, %T, %X and %c. The %- modifier accepts unpadded day/month/clock fields.

Missing years default to 1900. Two-digit years use 1969 through 2068. Parsing uses an isolated invariant calendar and does not consult the current culture or timezone.

Use `%Y-%j` for an ordinal date or `%G-W%V-%u` for an ISO week date. Weekday 1 is Monday in ISO layouts. Week 53 is an error in an ISO year that has only 52 weeks. Gregorian layouts use `%U` for weeks starting Sunday or `%W` for weeks starting Monday, paired with `%w` where Sunday is 0.

```sql
SELECT strptime('2024-060', '%Y-%j');          -- 2024-02-29
SELECT strptime('2020-W53-5', '%G-W%V-%u');  -- 2021-01-01
SELECT try_strptime('2023-366', '%Y-%j');     -- NULL
```

`%n` reads one through nine fractional digits exactly. It must be the final field in unzoned layouts; timezone layouts also permit it before the zone field. See [nanosecond parsing](NanosecondParsing.md) for precision and range details. Escaped `%%n` remains literal text.

`%z` accepts signed UTC offsets in `+HH`, `+HHMM`, or `+HH:MM` form, with hours from 00 to 23 and minutes from 00 to 59. `%Z` accepts recognized named timezones, including IANA names, UTC, GMT and common US timezone abbreviations. Named zones apply the offset for the parsed calendar date. Invalid names, malformed offsets, daylight-saving gaps and instants outside the supported calendar return null for `try_strptime` and raise `FormatException` for `strptime`. Each layout accepts one timezone field; padding modifiers on timezone fields are invalid.

Timezone layouts return UTC `DateTimeOffset` instants (or exact UTC `NanosecondTimestamp` values for `%n`) and declare `TIMESTAMP WITH TIME ZONE` for a literal format or constant format list. A list containing any timezone layout promotes successful ordinary layouts to UTC instants too. Ordinary layouts return `DateTime` timestamps. Parsing a zone does not depend on the machine's current timezone.

Use `TIMESTAMPTZ` for typed columns and casts of absolute instants. Casting an ordinary timestamp or date to this type interprets its calendar fields in the [session time zone](SessionSettings.md#time-zone), which defaults to UTC. Casting an instant to `TIMESTAMP`, `DATE`, or `TIME` extracts its local calendar fields. `typeof` and `pg_typeof` retain the aware type even for null results.

```sql
SELECT strptime('2024-01-02 03:04 +02:30', '%Y-%m-%d %H:%M %z');
-- 2024-01-02 00:34:00 UTC
SELECT strptime('2024-07-02 America/New_York', '%Y-%m-%d %Z');
-- 2024-07-02 04:00:00 UTC
```

Each bound expression retains two translated formats in a thread-safe cache. Changing layouts replace the older entry without retaining an unbounded set.

Timezone layouts cache a cursor that follows the complete format. Numeric offsets are located independently of adjacent literal letters such as `T` or `UTC`. Named timezone fields have a maximum length of 255 characters. Oversized fields fail before timestamp text is normalized. Suffix disambiguation checks at most 255 bounded candidates against the original input, then normalizes timestamp text once for the selected boundary.
