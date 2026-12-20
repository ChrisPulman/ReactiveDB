# Time zone catalog

`pg_timezone_names()` returns the names accepted by `timezone` and `AT TIME ZONE`.
The relation spelling `pg_timezone_names` and the `pg_catalog` qualification are also supported.

```sql
SELECT name, abbrev, utc_offset, is_dst
FROM pg_timezone_names()
WHERE name = 'America/New_York';
```

The columns are the IANA identifier (`name`), active IANA abbreviation (`abbrev`),
an `INTERVAL` east of UTC (`utc_offset`), and a boolean daylight saving flag (`is_dst`).
Aliases are listed separately, with the same state as their target. Abbreviations
can be numeric and are not unique. Negative daylight saving counts as daylight saving.

All rows and references in a statement use one captured statement instant,
independent of the enclosing transaction's start. Filtering, projection, ordering,
aggregation, joins and cancellation use the ordinary SQL pipeline.

The catalog uses the embedded IANA 2025b data, including historical abbreviation
changes and recurring future rules. It does not consult host time zone settings,
load plugins or require reflection. To regenerate the data from an extracted IANA
release, run `dotnet run --file scripts/GenerateZoneData.cs -- <release-folder>`.
