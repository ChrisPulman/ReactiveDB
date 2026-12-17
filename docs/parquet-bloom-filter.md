# Parquet Bloom filters

ParquetBloomFilter implements split block Bloom membership with XXH64 seed zero. Construct with a positive multiple of 32 bytes (at most 128 MiB), add raw physical value bytes, then export blocks using ToBytes. FromBytes copies raw little endian blocks; the Thrift header is outside this API.

Encode numeric physical values in little endian order. Strings use their UTF-8 bytes without a length prefix. Null values are omitted by the caller. Empty byte arrays are valid physical values. Positive membership answers may be false positives; inserted values always match. Instances require external synchronization for concurrent writes.

Specification: https://parquet.apache.org/docs/file-format/bloomfilter/
