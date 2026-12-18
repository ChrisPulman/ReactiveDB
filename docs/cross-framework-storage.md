# Cross-framework storage exchange

`scripts/CrossFrameworkStorage.cs` checks STORAGE-13 for the legacy checkpoint and the opt-in `RDBPAGE1` paged checkpoint. It packs the current source with warnings as errors, or uses a supplied package. Then it publishes `tests/ReactiveDB.StorageExchange` as separate .NET 10 and .NET 11 Native AOT executables against that exact package.

```powershell
dotnet run --file scripts/CrossFrameworkStorage.cs
dotnet run --file scripts/CrossFrameworkStorage.cs -- C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
```

For each format and direction (.NET 10 to .NET 11 and .NET 11 to .NET 10), the writer executable:

1. Creates a SQL table and a sequence.
2. Commits rows containing integer, decimal, double, Boolean, date, timestamp, BLOB, list, Unicode text and NULL values.
3. Creates a typed `readings` table from a `TableDefinition<int, Reading>` registered with source-generated `JsonTypeInfo<Reading[]>` metadata. The rows contain decimal, nullable double (including -0.0), `DateTimeOffset` with sub-second offsets and `string[]` values.
4. Publishes a checkpoint with `CheckpointAsync` or `CheckpointPagedAsync`.
5. Leaves SQL insert, update, delete and sequence commits in the WAL, followed by one typed commit that inserts, updates and deletes `readings` rows.

The script then decodes the files independently. It checks the `RDBPAGE1` magic, page version, page ordinals, page digests and declared length, or the legacy SHA-256 prefix. It requires the `ReactiveDB/Checkpoint2` tag and the reported checkpoint version. Each `ReactiveDB/WAL1` segment must have a contiguous name and version, a parent commit identity matching its predecessor, and a new commit identity. The checkpoint and at least one segment must contain a typed `readings` entry with a table version and a row array. It hashes every file, including the lock sidecar and WAL segments.

The reader executable on the other runtime runs `DatabaseIntegrity.CheckAsync` and `DatabaseFile.OpenAsync` without writing. Both views must report the final version and produce the exact expected rendering of every SQL row and the sequence position. Separately, they must match the expected typed rows read through the codec, and the same rows projected through their SQL column bindings, whose names and order form the expected schema. Strings are compared as UTF-8 bytes and doubles as IEEE-754 bit patterns. The script then requires the writer's version, SQL value digest and typed row digest, and unchanged file bytes.

The script exits on the first failure and deletes its temporary directory. It adds no stored fixtures or binaries.

## Limits

- `DatabaseSnapshot.CommitId` is internal. The reader confirms commit identity through the recovered version and the unchanged bytes of the chain that the script decoded. It does not compare the identity in memory.
- The exchange covers SQL tables, sequences and one source-generated typed table. It does not cover views, maps, structs, intervals or extension state.
- The script verifies one runtime identifier per run, the host's current runtime. It does not exchange files across operating systems or architectures. CI does not run it yet.
- It does not cover released-version fixtures, migration, generation-3 files or other STORAGE-14 cases.
