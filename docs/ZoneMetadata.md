# Time-zone version metadata

ReactiveDB uses an embedded IANA time-zone database. The current build embeds
release `2025b`, independent of the host's time-zone data. Query the runtime
release with this VARCHAR function.

```sql
SELECT timezone_version();
-- '2025b'
```

Every checkpoint from `ReactiveDB/Checkpoint4` and every journal record from
`ReactiveDB/WAL3` contains the release. Each records the embedded
release as a string after its commit identity GUID fields and before its
entries. This includes backups created by serializing a snapshot. A byte-copy backup
retains the original payload and its version.

Recovery requires a well-formed release: a year and one or two lowercase letters. A missing or malformed field raises
`InvalidDataException`. Before the first write, upgrade all readers and keep a copy of the checkpoint
and its complete journal together. Older releases reject the new formats.

## Files of another release

A file opens with every well-formed release. The library then uses its embedded rules for the whole database:

- **Stored values stay as they are.** A `TIMESTAMPTZ` cell is an instant, and an ordinary cell is never recomputed.
- **Values that depend on zone rules are rebuilt before the first query.** These are generated columns, primary keys and
  unique constraints over them, and all indexes. They are not stored in the file, so opening does not write. The next
  journal segment and the next checkpoint record the embedded release. `DatabaseIntegrity.CheckAsync` and
  `Database.FromCheckpointAsync` give the same results.
- **`CHECK` constraints and foreign keys that depend on zone rules are not applied to stored rows.** A row that satisfied
  its constraint with the earlier rules stays readable. The next write of a row enforces the constraint with the embedded rules.
- **A conflict is an error.** If two rows get the same primary or unique key, or a required generated value cannot be computed,
  the open raises `InvalidDataException` with the table and the reason. No file changes. Open the file with the
  version that wrote it, change the rows or the constraint, and open it again.

A journal entry has the new content of a changed row, but not the row that it replaced. That is not sufficient when the primary key is a generated
column that depends on zone rules. The journal then lists the new and the replaced row among the removed rows. Earlier versions
replay these entries correctly, so the format version did not change. Versions through `0.0.1-alpha.5` did not list them. If such a journal has another release
and changes such a table, the open is refused. Open the database with the version that wrote it, run a checkpoint, and open it again.

Versions through `0.0.1-alpha.5` reject every file whose release differs from their own. A downgrade is therefore refused after the
first write with a newer release, and never gives different results.

### Fixtures of another release

`tests/ReactiveDB.Tests/Fixtures/ZoneRelease` contains two databases with release `2024b`, in which `America/Asuncion` still changed its clocks in 2025.
The `zones-2024b` files were written by the current library and the `unlisted-2024b` files by the library before this change,
each compiled with the zone table of `2024b`. To write them again, extract `tzdata2024b.tar.gz` (SHA-256
`70e754db126a8d0db3d16d6b4cb5f7ec1e04d5f261255e4558a67fe92d39e550`) from iana.org and run in a separate copy of the repository:

```shell
dotnet run --file scripts/GenerateZoneData.cs -- <extracted tzdata folder>
dotnet run --file scripts/WriteZoneReleaseFixture.cs -- <empty folder>
```

Commit identities are random, so the bytes differ in each run.

| File | SHA-256 |
| --- | --- |
| `unlisted-2024b.08.wal` | `27d37e8207da4d541302dbfb53ac83bc08850492219ed8582559303221394beb` |
| `unlisted-2024b.09.wal` | `1b940eb771adfb1b8cf5d36bc7db2de6e934e2c3b8cfe325c02b643267f302fc` |
| `unlisted-2024b.10.wal` | `8149843486445bd515f709049fb5c4f96e851ae9e461d1cd9f3164c9f14d1faf` |
| `unlisted-2024b.dbrx` | `4a72c17dc8643d060e349c5ffbbc4e669992664e099edcf52eceed5d94027752` |
| `zones-2024b.08.wal` | `0163033dd9db419333c89d935151f532d05c55eb62378ceb298f03e01f63f9a8` |
| `zones-2024b.09.wal` | `3e46eb88c85569cc734e74a759a7ad85d6054ee380101873ad18aef48e1af82d` |
| `zones-2024b.10.wal` | `92f0dada81edada6ad08e1723f7a61ff2e64aef665e40523807d90dd83387d05` |
| `zones-2024b.dbrx` | `f1dd738de9b4f27e87521abab243b3967937b3b01f26c80ef2b0fe7fe48acf3c` |
## Files without a release

Earlier supported checkpoint and journal formats remain readable. They have
no recorded time-zone release, so their provenance is unknown. Reopening one
does not establish which zone data produced prior values. A later new-format
serialization records the current runtime release. Earlier computations retain unknown provenance.

`timezone_version()` reports the running library's embedded release. See [time zone
conversions](timezone.md) for named-zone behavior and data regeneration.
