# ORC metadata and statistics

Reference `ReactiveDB.Orc` and import the `ReactiveDB` namespace. Pass complete
file bytes to `OrcFile.ReadMetadata(ReadOnlySpan<byte> file)` to inspect the
validated footer without materializing data rows. The returned `OrcMetadata`
describes the file and its physical schema. This API does not require an
embedded database or register SQL functions. For a seekable stream, await `OrcFile.ReadMetadataAsync(source, cancellationToken)` to read the directory without loading the stripes.

Metadata parsing is not a full integrity scan. It validates the metadata it
consumes, but does not decode every data page or establish the correctness of
skipped payloads. See [ORC interchange](OrcInterchange.md) for row reading and
[writing ORC files](OrcExport.md) for supported export types.

## File fields

| Member | Meaning |
| --- | --- |
| `RowCount` | Declared total logical rows |
| `Stripes` | Stripe offsets and component lengths |
| `Types` | Physical schema types in preorder, including the root |
| `Calendar` | `Unknown`, `JulianGregorian` or `ProlepticGregorian` |
| `WriterId` | Optional numeric writer identifier |
| `RowIndexStride` | Optional declared row-index stride |
| `SoftwareVersion` | Optional writer software text |
| `UserMetadata` | User names mapped to opaque `ReadOnlyMemory<byte>` values |
| `Statistics` | File-level statistics in physical type preorder |

Absent optional numeric or text fields are null. Missing user metadata and
statistics produce empty collections. An absent calendar is `Unknown`. User metadata
bytes are opaque and are not automatically decoded as text. Duplicate keys
and entries missing a required key or value are malformed metadata.

## Type fields

`OrcType.Kind` identifies the physical type. `Children` contains child type
identifiers, while `FieldNames` names structure children. `MaximumLength`
exposes an optional text-length declaration. `Precision` and `Scale` expose
optional decimal declarations. `Attributes` is a read-only string map for
type attributes. Missing declarations remain null and an absent attribute
map is empty. Duplicate or incomplete attribute entries are rejected.

Use physical type identifiers when associating statistics with types. The
root occupies its own position. A statistics list may be absent or contain
only a prefix of the physical schema, so check its length before indexing.
Do not align it solely with visible top-level field names or a projected
column order.

## Column statistics

Every property on `OrcColumnStatistics` is optional. Null means that the
statistic was not supplied, rather than zero, false or an empty value.

| Property | Representation |
| --- | --- |
| `NumberOfValues` | Non-null value count as nullable `ulong` |
| `HasNull` | Nullable null-presence flag |
| `BytesOnDisk` | Nullable encoded byte count |
| `TrueCount` | Nullable Boolean true count |
| `BinarySum` | Nullable aggregate binary length |
| `Integer` | Nullable minimum, maximum and sum carried as `long` values |
| `FloatingPoint` | Nullable minimum, maximum and sum carried as `double` values |
| `Decimal` | Nullable minimum, maximum and sum preserved as strings |
| `Text` | Minimum, maximum, sum and optional lower and upper bounds |
| `Date` | Signed encoded-day minimum and maximum |
| `Timestamp` | Raw minimum, maximum, UTC bounds and nanosecond components |
| `Collection` | Nullable collection minimum, maximum and sum carried as `ulong` values |

Range carriers use `OrcRangeStatistics<T>` with nullable member types, such
as `OrcRangeStatistics<long?>`. Individual bounds or sums can be absent even
when their containing statistics record exists. Decimal strings preserve
the metadata spelling and should not be assumed to fit `System.Decimal`.
Text lower and upper bounds are distinct from exact minimum and maximum
values. These fields expose stored metadata and do not add predicate
pushdown or guarantee that a statistic is available for every column.

## Calendar and temporal interpretation

When the calendar is missing, `Calendar` reports `Unknown` and DATE decoding
uses Gregorian interpretation for `DateOnly`. Explicit `ProlepticGregorian`
uses that calendar throughout. Explicit `JulianGregorian` is handled for
historical DATE values using the declared hybrid calendar. The last Julian day is 1582-10-04 and the next day is 1582-10-15. A Julian leap date that cannot be expressed as a Gregorian `DateOnly`, such as 1500-02-29, raises `FormatException`. Applications
should retain the calendar declaration when exchanging historical dates.

`OrcDateStatistics` retains encoded signed day bounds rather than silently
turning them into `DateOnly` values. `OrcTimestampStatistics` similarly keeps
its wire fields, including separate UTC and nanosecond bounds. Timestamp row
values continue to retain their wire components and writer-zone information.
Reading metadata does not convert timestamps to the machine's local zone.

## Validation and ownership

Malformed protobuf fields, wrong wire types and malformed map entries raise
`FormatException`. Unsupported features remain subject to the reader's
existing explicit rejection rules. Read-only collection surfaces prevent
ordinary mutation through the metadata API. `ReadOnlyMemory<byte>` exposes
opaque bytes. Interpret those bytes according to the producer's metadata
contract when consuming application-specific entries.
