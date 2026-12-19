# Malformed-input regression corpus

These inputs reproduce failures found by the R22 security review
([docs/security-review.md](../../../../docs/security-review.md)). Each one leaked an
undocumented exception before its fix. `MalformedInputRegressionTests` replays
every file in each folder and requires the documented exception.

The inputs were found by seeded mutation of valid seed files with
`BoundedMutator`. They were captured by running the pre-fix decoders and keeping
one minimal input for each distinct pair of exception type and throwing frame.
The file name records the frame and the pre-fix exception.

## `checkpoint/`

Legacy checkpoint images: a 32-byte SHA-256 of the payload followed by the JSON
payload. Each JSON payload was mutated and then rehashed so that it passes the
checksum. Every image must now raise `InvalidDataException` from
`DatabaseFile.OpenAsync`, `DatabaseIntegrity.CheckAsync` and
`DatabaseRestore.RestoreAsync`. The source file must be left unchanged, and restore must leave no destination or
temporary file.

| File | Pre-fix exception and frame |
| --- | --- |
| `cast-resolve-format.dbrx` | `FormatException` in `SqlCast.Resolve` |
| `column-constructor-format.dbrx` | `FormatException` in the `SqlColumn` constructor |
| `column-convert-value-format.dbrx` | `FormatException` in `SqlColumn.ConvertValue` |
| `layout-build-invalid-operation.dbrx` | `InvalidOperationException` in `SqlLayout.Build` |
| `map-create-format.dbrx` | `FormatException` in `SqlMap.Create` |
| `map-type-decode-format.dbrx` | `FormatException` in `SqlMapType.Decode` |
| `map-type-format.dbrx` | `FormatException` in `SqlMapType` |
| `recovery-framing-name-invalid-operation.dbrx` | `InvalidOperationException` in `RecoveryFraming.Name` |
| `sequence-storage-read-format.dbrx` | `FormatException` in `SqlSequenceStorage.Read` |
| `sequence-storage-read-invalid-operation.dbrx` | `InvalidOperationException` in `SqlSequenceStorage.Read` |
| `table-storage-read-argument.dbrx` | `ArgumentException` in `SqlTableStorage.Read` |
| `table-storage-read-cell-invalid-operation.dbrx` | `InvalidOperationException` in `SqlTableStorage.ReadCell` |
| `table-storage-read-indexes-index-out-of-range.dbrx` | `IndexOutOfRangeException` in `SqlTableStorage.ReadIndexes` |
| `table-storage-read-indexes-invalid-operation.dbrx` | `InvalidOperationException` in `SqlTableStorage.ReadIndexes` |
| `table-storage-read-invalid-operation.dbrx` | `InvalidOperationException` in `SqlTableStorage.Read` |
| `table-storage-read-row-invalid-operation.dbrx` | `InvalidOperationException` in `SqlTableStorage.ReadRow` |
| `unique-index-constructor-format.dbrx` | `FormatException` in the `SqlUniqueIndex` constructor |
| `view-constructor-argument-null.dbrx` | `ArgumentNullException` in the `SqlView` constructor |
| `view-read-index-out-of-range.dbrx` | `IndexOutOfRangeException` in `SqlView.Read` |
| `view-read-invalid-operation.dbrx` | `InvalidOperationException` in `SqlView.Read` |

## `parquet/`

| File | Pre-fix exception and frame | Required exception |
| --- | --- | --- |
| `read-text-value-decoder-fallback.parquet` | `DecoderFallbackException` in `Parquet.ReadTextValue` | `FormatException` |

## `sql/`

Each file holds one SQL statement and must raise `FormatException`.

| File | Pre-fix exception and frame |
| --- | --- |
| `json-aggregate-structure-json-reader.sql` | `JsonReaderException` in `SqlJsonAggregate.Structure` |
| `json-contains-evaluate-json-reader.sql` | `JsonReaderException` in `SqlJsonContains` |
| `json-edit-edit-json-reader.sql` | `JsonReaderException` in `SqlJsonEdit.Edit` |
| `json-edit-replacement-json-reader.sql` | `JsonReaderException` in `SqlJsonEdit.Replacement` |
| `json-transform-json-reader.sql` | `JsonReaderException` in `SqlJsonTransform` |
