# Parquet Bloom probes

Call Parquet.ProbeBloomFiltersAsync(stream, schemaPath, physicalBytes, cancellationToken) to probe matching column chunks in footer order. The stream must support reading and seeking and remains open. Results are nullable: absent filters yield null, false excludes the value, and true permits false positives.

ReadBloomFiltersAsync exposes independently owned filters for inspection; mutating a returned filter does not change the stream.

Use exact path components and physical bytes. Variable byte arrays omit their length prefix; numeric values use their physical little endian representation.

The QueryBloomProbeAsync stream extension projects row_group_id and might_contain using parquet_bloom_probe('input'). The path and physical bytes are explicit API arguments.

The reader supports split block filters with XXH64 and no compression. Bitsets are bounded to 128 MiB; compact headers are bounded to 1024 bytes. Offsets and optional total serialized lengths must remain before the footer. Unsupported headers and inconsistent lengths throw FormatException. This function only reports probe results. For automatic row-group skipping, see [Parquet row-group pruning](ParquetPruning.md).

Format reference: https://parquet.apache.org/docs/file-format/bloomfilter/
