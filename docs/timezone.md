# Time zone conversions

`timezone(zone, timestamp)` interprets a `DateTime` wall clock in the named zone and returns a UTC `DateTimeOffset` instant. `timezone(zone, instant)` renders a `DateTimeOffset` as a local `DateTime` with unspecified kind. Nest these calls to convert between named zones.

Null arguments produce null; unknown names, numeric offsets, unsupported values and incorrect arity produce `FormatException`. The unknown-name message names the zone data release.

## Zone data

Named zones come from the IANA time zone database, release `2025b`, compiled into the library. The host's ICU, Windows or `/usr/share/zoneinfo` data is never read, so every platform gives the same answer. ReactiveDB includes the full set of zone definitions. Use `timezone_version()` to inspect the embedded release. New [checkpoint and journal headers](ZoneMetadata.md) record this value.

- every zone and every backward-compatible link (for example `US/Eastern` and `Asia/Calcutta`), matched without regard to case;
- `Etc/GMT±N` and `UTC` fixed offsets;
- each zone's full history from local mean time onward, including half-hour daylight saving time (`Australia/Lord_Howe`) and skipped dates (`Pacific/Apia` skipped 30 December 2011);
- the zone's recurring daylight saving rules after its last listed transition, so dates in any later year keep changing clocks.

A repeated local time takes the later occurrence, which is standard time when daylight saving ends. A skipped local time applies the offset in effect before the transition, so it renders that much later. Offsets are resolved to the second.

## Regenerating the data

`src/ReactiveDB/Generated/IanaZones.generated.txt` is generated; do not edit it. It holds one line per zone (offsets, base-36 transition deltas and the recurring rules) and one per link, about 144 KB in all. Its first line starts with the release, which the library reports in error messages.

To move to a new release, download and extract the `tzdata` archive from [iana.org](https://www.iana.org/time-zones), then from the repository root run:

```shell
dotnet run --file scripts/GenerateZoneData.cs -- <extracted tzdata folder>
```

The generator is pure C#: it reads the `Zone`, `Rule` and `Link` lines of `africa`, `antarctica`, `asia`, `australasia`, `europe`, `northamerica`, `southamerica`, `etcetera` and `backward`, and follows `zic` semantics. It does not need `zic`. Plan a storage compatibility transition before shipping new rules. A changed release rejects existing versioned files unless the reader can provide their pinned rules. Update the release expectations in the zone and storage tests, exchange verifier and documentation, then check changed zones against the release's `NEWS`.
