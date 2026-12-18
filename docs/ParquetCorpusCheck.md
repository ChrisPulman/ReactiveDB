# Optional local Parquet corpus check (R19)

Run from the repository root with the .NET SDK used by this checkout:

```text
dotnet run --file scripts/CheckParquetCorpus.cs --framework net10.0 -- /absolute/path/to/parquet-testing/data
dotnet run --file scripts/CheckParquetCorpus.cs --framework net11.0 -- /absolute/path/to/parquet-testing/data
```

The typed project reference selects the matching ReactiveDB target framework and builds it if necessary. No runtime reflection, fixture downloads, shell scripts, or fixture packages are used. The script reads top-level `*.parquet` files in ordinal filename order. Normal builds and CI do not run this optional check or require the corpus. Supply data locally; the script never changes it.

The SDK still follows the checkout's normal package restore requirements when compiling the file app and project reference. Pre-restore dependencies for offline use; subsequent invocations can use `--no-restore` or `--no-build` as appropriate. The checker itself performs no network requests.

For repeatability, pin the corpus checkout and ReactiveDB revision and retain the complete output and SDK version. The local verification corpus was Apache Parquet testing commit `dd09f3582a7aa86ad6cc6d8445972c845b7b9698`. The [Apache corpus](https://github.com/apache/parquet-testing) documents its sample data and bad-data directories separately. This command targets its `data` directory; arbitrary bad-data files receive failure classifications unless explicitly recognized below.

For every readable file the checker compares file and column metadata group structure, ordered column paths across row groups, and decoded row counts with footer counts. It also compares typed file row counts with SQL `parquet_file_metadata`, and typed column value counts with SQL `parquet_metadata`. It checks leaf-column count multiplied by row-group count against chunk count, valid row-group indices, and nonnegative value counts. Each file has a 30-second cancellation budget. Cancellation requires cooperative reader support.

Exact cells are checked for `single_nan.parquet`, `float16_zeros_and_nans.parquet`, `float16_nonzeros_and_nans.parquet`, `json.parquet`, and `bson.parquet`, including nulls, signed half zero and NaNs. Other successful files explicitly say `cells=unverified`: metadata and row-count agreement cannot establish cell correctness. Output hashes are repeat-run diagnostics, not an independent oracle or a canonical Parquet representation; dictionary enumeration, nested values and framework formatting can affect them.

Despite its filename, the pinned `single_nan.parquet` fixture stores a single null `mycol` cell. Its exact-cell check expects null.

The two named `datapage_v1-corrupt-checksum.parquet` and `rle-dict-uncompressed-corrupt-checksum.parquet` files must reach row decoding and throw a checksum-related `FormatException`. Earlier failures, different exceptions and successful decoding all fail. Filenames identify fixtures, so do not rename or replace the pinned files while interpreting fixture results.

Exit codes:

| Code | Meaning |
| --- | --- |
| 0 | Every supplied file passed its applicable checks or expected checksum rejection. |
| 1 | At least one unexpected behavior, malformed input, timeout, metadata mismatch or fixture mismatch. |
| 2 | Invalid arguments, missing/empty corpus or setup failure. |
| 3 | Explicit `NotSupportedException` gaps, with no unexpected failures. |

Unsupported files remain visible per file and produce a nonzero incomplete result. There is no exception-message allowlist for unrelated errors. Nested structures, codecs and logical annotations can remain unsupported depending on the checked revision. Subdirectories and files with suffixes such as `.parquet.encrypted` are outside this top-level scan. A full corpus can therefore return a nonzero status; retain those gaps for investigation. A supplied subset is useful for focused checks, but its exit code says nothing about files absent from that subset. Required fixture presence is intentionally not imposed on user-supplied corpora.
