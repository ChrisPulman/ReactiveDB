# FILE inline checksum verification

The internal `ParquetFileChecksum.Verify` helper accepts complete inline bytes and an optional checksum token. It does not read streams, resolve URIs, or perform network access. It does not yet participate in parent FILE validation.

Tokens follow the [Apache FILE specification](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#file): exact algorithm names and lowercase hexadecimal digests. SHA-256 uses the BCL, CRC32 reuses the managed gzip checksum, and CRC32C uses the reflected Castagnoli polynomial with initial/final complements. An empty byte array is available inline data; null means no inline data.

Outcomes distinguish verified, mismatch, malformed, absent, no inline data, unsupported algorithm, and opaque ETAG. Unknown algorithms and optional legacy algorithms are not verified. ETAG is never interpreted as a digest. Digest syntax is checked before reporting unavailable inline bytes.

Tests include the published [file_reference rows](https://github.com/apache/parquet-testing/blob/master/data/file_reference.md), empty values, standard numeric CRC vectors, mutations, malformed tokens, and unavailable data. The unsealed `ParquetFileChecksumBenchmarks` recomputes each supported digest and returns its actual verification result.
