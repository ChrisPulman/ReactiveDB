# Independent Parquet fixtures

ReactiveDB did not write any file in this folder. `ParquetMatrixTests`, `ParquetMatrixFailureTests` and `ParquetIdFixtureTests` read them.

## Files written with pyarrow

- Tool: pyarrow 27.0.0 (Apache Arrow C++ 27.0.0, Apache License 2.0), installed from PyPI, on CPython 3.15.0 for Windows x64.
- Command, from this folder: `python -I generate.py .`
- Date: 26 December 2026.

| Files | Contents |
| --- | --- |
| `values-<codec>-v<page>.parquet` | 140 rows. One column for each legal pair of encoding and type, named `<encoding>_<type>`, and a nested list column. |
| `dictionary-<codec>-v<page>.parquet` | 140 rows with the older `PLAIN_DICTIONARY` identifier. |
| `identifiers.parquet` | Lists of structs, nested lists and a map, all with field identifiers. |
| `duplicate-identifiers.parquet` | Two columns with the same field identifier. |

`<codec>` is `none`, `snappy`, `gzip`, `brotli`, `zstd` or `lz4raw`. `<page>` is the data page version, 1 or 2. The encodings are PLAIN, PLAIN_DICTIONARY, RLE_DICTIONARY, RLE, DELTA_BINARY_PACKED, DELTA_LENGTH_BYTE_ARRAY, DELTA_BYTE_ARRAY and BYTE_STREAM_SPLIT.

The data is synthetic. `ParquetMatrixFixtures.cs` computes the expected values from the formulas in `generate.py`. It does not read them from the files. pyarrow writes its version into each file, so another version gives different bytes.

## Files from Apache parquet-testing

Repository: https://github.com/apache/parquet-testing, revision `dd09f3582a7aa86ad6cc6d8445972c845b7b9698`, Apache License 2.0. The license text is in [LICENSE.txt](../ParquetDecimal/LICENSE.txt). That revision has no NOTICE file.

| File | Source | Writer |
| --- | --- | --- |
| `hadoop_lz4_compressed.parquet` | `data/hadoop_lz4_compressed.parquet`, unchanged | parquet-mr 1.10.1 |
| `non_hadoop_lz4_compressed.parquet` | `data/non_hadoop_lz4_compressed.parquet`, unchanged | parquet-cpp 1.5.1 |
| `alp-rowgroups-1-4.zstd.parquet` | `data/alp_extended.zstd.parquet`, modified | Arrow C++ 23.0.0 |

The ALP source file has 218,992 bytes (SHA-256 `b14ebd02c6584a451a9d1ca2d09504156254a7fb7316d0abb0efce38590bedb0`). This folder has a smaller version without the first row group:

`python -I trim_alp.py alp_extended.zstd.parquet alp-rowgroups-1-4.zstd.parquet`

`trim_alp.py` uses only the Python standard library. It copies the page bytes unchanged and rewrites the footer with new offsets. The removed row group contains the NaN, infinity and all-exception vectors. To test the complete file, set `REACTIVEDB_ALP_FIXTURE` to its path and run `ParquetAlpTests`.

## Not covered by an independent file

- The deprecated `BIT_PACKED` level encoding. pyarrow cannot write it, and the reader rejects it.
- ALP and the deprecated LZ4 codec in every combination. Each has only the files above.
- LZO. The format defines it, but neither pyarrow nor ReactiveDB supports it.
