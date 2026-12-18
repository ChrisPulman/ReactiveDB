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

Exact cells are checked for `single_nan.parquet`, `float16_zeros_and_nans.parquet`, `float16_nonzeros_and_nans.parquet`, `json.parquet`, and `bson.parquet`, including nulls, signed half zero and NaNs. Other successful files explicitly say `cells=unverified`: metadata and row-count agreement cannot establish cell correctness. Output hashes are repeat-run diagnostics, not an independent oracle or a canonical Parquet representation; dictionary enumeration and framework formatting can affect them. Nested fixtures are checked as described below.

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

## Nested content oracle (R19)

The checker recursively walks list elements, ordered map entries and named struct fields. It compares every row, including list lengths, entry order, null elements, null nested containers and empty containers. The fixture text uses `[]`, `map[]` and `<null>` as distinct shapes; nested strings carry their length and a string tag to distinguish text from nulls and numeric leaves. In particular `nested_maps.snappy.parquet` rows with key `c` and `d` distinguish a null inner map from an empty inner map; `list_columns.parquet` distinguishes a null list from a list containing a null element. A map without a value field is the ordered key list, while a map with present but null values retains its entries.

Independent expected content comes from Apache reference material:

- [Legacy two-level list generator](https://github.com/apache/parquet-testing/blob/dd09f3582a7aa86ad6cc6d8445972c845b7b9698/data/old_list_structure.md): one `[[1,2],[3,4]]` row.
- [Map without values generator and expected rows](https://github.com/apache/parquet-testing/blob/dd09f3582a7aa86ad6cc6d8445972c845b7b9698/data/map_no_value.md): three groups of three ascending keys, null-valued maps, key-only lists and equivalent lists.
- [Apache Arrow Rust record reader tests](https://github.com/apache/arrow-rs/blob/615a75d2c8fc7fa20d5b7171b467c63783115314/parquet/src/record/reader.rs): `test_file_reader_rows_projection_map`, `test_file_reader_rows_projection_list`, and `test_tree_reader_handle_primitive_repeated_fields_with_no_annotation` specify nested map/list entries and repeated primitive rows.
- [Apache Arrow Go list column regression](https://github.com/apache/arrow-go/pull/378/files): all three integer/string list rows, including the null string list and null list elements.
- [Apache corpus README](https://github.com/apache/parquet-testing/blob/dd09f3582a7aa86ad6cc6d8445972c845b7b9698/data/README.md): `null_list.parquet` contains an empty list.

For a focused smoke check, copy these six pinned corpus files to a new temporary directory and run both framework commands above against that directory: `old_list_structure.parquet`, `map_no_value.parquet`, `nested_lists.snappy.parquet`, `nested_maps.snappy.parquet`, `repeated_primitive_no_list.parquet`, and `list_columns.parquet`. Every file must report `cells=fixture`, with zero failures and zero unsupported gaps. This requires a reader revision supporting these nested shapes.

Negative scenarios use disposable script/corpus copies only. Change one expected leaf, reverse two expected entries, replace the null inner map with `map[]`, replace the null string list with `[]`, or remove a row: each must produce a fixture mismatch and exit 1. Running against a nonexistent or empty directory must exit 2. No fixture files or external reader copies belong in the repository, and no production reader changes are required by this checker.

Local verification used isolated temporary reader copies: all six requested fixtures (20 rows) passed on .NET 10 and .NET 11, and the additional `null_list.parquet` empty-list fixture passed on both frameworks after its logical-type support became available. Five disposable checker mutations (leaf, map order, null inner map, null outer list and expected row count) each returned 1; a nonexistent directory returned 2. These checks do not establish correctness for other corpus files, and older reader revisions can still reject supported fixture shapes.
