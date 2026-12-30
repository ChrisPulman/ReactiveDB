# Cross-framework storage exchange

Typed tables use `ReactiveDB/Checkpoint4` and `ReactiveDB/WAL3`. New SQL tables select `ReactiveDB/Checkpoint7` and `ReactiveDB/WAL6`, and other catalog features select [the versions they need](legacy-persistence-fixtures.md). Each stores the time-zone catalog string `2025b` immediately after its commit GUID fields. A file of another release opens, and [everything that depends on zone rules is rebuilt](ZoneMetadata.md#files-of-another-release). Supported older payloads remain readable without rewriting them. Legacy digest framing, `RDBPAGE1` and `RDBRX003` remain distinct existing container formats.


`scripts/CrossFrameworkStorage.cs` checks STORAGE-13 for legacy, opt-in `RDBPAGE1`, and allocated `RDBRX003` checkpoints. It packs the current source with warnings as errors, or uses a supplied package. Then it publishes `tests/ReactiveDB.StorageExchange` as separate .NET 10 and .NET 11 Native AOT executables against that exact package.

```powershell
dotnet run --file scripts/CrossFrameworkStorage.cs
dotnet run --file scripts/CrossFrameworkStorage.cs -- C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
```

For each format and direction (.NET 10 to .NET 11 and .NET 11 to .NET 10), the writer executable:

1. Creates a SQL table and a sequence.
2. Commits rows containing integer, decimal, double, Boolean, date, timestamp, BLOB, list, Unicode text and NULL values.
3. Creates a typed `readings` table from a `TableDefinition<int, Reading>` registered with source-generated `JsonTypeInfo<Reading[]>` metadata. The rows contain decimal, nullable double (including -0.0), `DateTimeOffset` with sub-second offsets and `string[]` values.
4. Publishes a checkpoint with `CheckpointAsync`, `CheckpointPagedAsync`, or `CheckpointFormat3Async`. Format 3 also publishes a predecessor before the typed-table commit to exercise an in-place root flip and retained WAL.
5. Leaves SQL insert, update, delete and sequence commits in the WAL, followed by one typed commit that inserts, updates and deletes `readings` rows.

The script checks legacy and `RDBPAGE1` framing, digests, the `ReactiveDB/Checkpoint7` tag and `2025b` catalog identifier, checkpoint version and typed table entry. For `RDBRX003`, it independently checks both superblock digests, feature masks, generations, sequences and the WAL linking their commit identities. Its reader uses the library to verify the allocated pages. In all formats, each inspected `ReactiveDB/WAL6` segment must have a contiguous name and version, the expected parent commit identity, and a new commit identity. At least one segment must carry typed changes. The script hashes every file, including the lock sidecar and WAL segments.

The reader executable on the other runtime runs `DatabaseIntegrity.CheckAsync` and `DatabaseFile.OpenAsync` without writing. Both views must report the final version and produce the exact expected rendering of every SQL row and the sequence position. Separately, they must match the expected typed rows read through the codec, and the same rows projected through their SQL column bindings, whose names and order form the expected schema. Strings are compared as UTF-8 bytes and doubles as IEEE-754 bit patterns. The SQL writer uses `CAST('-0.0' AS DOUBLE)` to produce negative zero directly. Fixed-point decimal literals do not preserve a separate zero sign. The script then requires the writer's version, SQL value digest and typed row digest, and unchanged file bytes.

The script exits on the first failure and deletes its temporary directory. It adds no stored fixtures or binaries.

## Limits

- `DatabaseSnapshot.CommitId` is internal. The reader confirms commit identity through the recovered version and the unchanged bytes of the chain that the script decoded. It does not compare the identity in memory.
- The exchange covers SQL tables, sequences and one source-generated typed table. It does not cover views, maps, structs, intervals or extension state.
- The script verifies one runtime identifier per run, the host's current runtime. It does not exchange files across operating systems or architectures.
- The [Verify workflow](../.github/workflows/verify.yml) runs it for each pull request in the Ubuntu x64 .NET 11 job, with the package that the API comparison already made. Windows, macOS and Arm64 are not part of CI.
- It does not cover released-version fixtures, migration, or other STORAGE-14 cases.
