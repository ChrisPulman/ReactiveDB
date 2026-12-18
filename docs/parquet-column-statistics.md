# Stored Parquet column statistics

`Parquet.ReadColumnMetadataAsync(stream, cancellationToken)` exposes an optional
`ParquetColumnMetadata.Statistics` object without reading data pages. The existing
column metadata constructor and positional deconstruction remain unchanged.

`NullCount` and `DistinctCount` are nullable: missing counts are unknown, while
zero is a stored zero. An absent statistics structure yields `Statistics == null`;
an empty structure yields a statistics object with all fields absent.

`MinValue` and `MaxValue` contain the modern stored bounds, independently falling
back to the corresponding deprecated signed bound when absent. `LegacyMin` and
`LegacyMax` retain those deprecated fields. Empty binary values remain empty and
take precedence over legacy values. Each exposed byte collection owns a copy and
rejects mutation. Bounds use PLAIN encoding without a variable-length byte-array
length prefix; callers must apply the column's physical/logical type and ordering.

`IsMinValueExact` and `IsMaxValueExact` preserve the nullable modern exactness
flags. Missing flags do not establish exactness, and flags do not describe a legacy
fallback bound. Modern bounds may be truncated valid bounds rather than values
actually present in the column.

Malformed known field types and counts outside zero through `NumValues` cause
`FormatException`. Unknown statistics fields are ignored for forward compatibility.

The [Parquet format statistics definition](https://github.com/apache/parquet-format/blob/master/src/main/thrift/parquet.thrift)
defines the field identifiers, null-count presence semantics, binary encoding,
legacy signed order and compact-header boolean flags used here.

`ParquetColumnStatisticsBenchmarks.Materialize` measures typed materialization and
owned bound copies from decoded compact fields.
