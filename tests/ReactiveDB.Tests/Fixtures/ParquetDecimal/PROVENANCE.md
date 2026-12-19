# Decimal fixture provenance

The verbatim base64 binary fixtures in ParquetDecimalFixturesTests.cs and ParquetDecimalBenchmarks.cs originate from Apache parquet-testing at revision dd09f3582a7aa86ad6cc6d8445972c845b7b9698.

Repository: https://github.com/apache/parquet-testing/tree/dd09f3582a7aa86ad6cc6d8445972c845b7b9698

Paths:

- data/byte_array_decimal.parquet
- data/fixed_length_decimal.parquet
- data/int32_decimal.parquet
- data/int64_decimal.parquet
- data/nested_lists.snappy.parquet and data/nested_maps.snappy.parquet, embedded in ParquetReferenceFixtures.cs

The embedded binary fixture bytes retain the original Apache License, Version 2.0 terms; see LICENSE.txt in this directory. The surrounding C# source is licensed under this repository's MIT license. The originating revision has no root NOTICE file.
