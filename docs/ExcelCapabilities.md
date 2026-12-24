# Excel adapter capabilities

`ReactiveDB.Excel` provides managed XLSX interchange through `ExcelWorkbook`. It has no spreadsheet application or external provider requirement. See [Excel interchange](ExcelInterchange.md) for row APIs and [Excel ranges](ExcelRanges.md) for rectangular reads.

| Capability | Read | Write | Limits and behavior |
| --- | --- | --- | --- |
| XLSX container | Yes | Yes | ZIP package with SpreadsheetML parts. Legacy XLS and encrypted containers are unsupported |
| Compression | ZIP package compression | ZIP package compression | Package entries must be unique. Reads reject more than 4,096 entries or 128 MiB of total uncompressed content |
| Worksheet selection | First sheet or exact named sheet | Single worksheet or ordered worksheet list | Streams remain caller owned |
| Sheet discovery | Workbook order | Names supplied by caller | Hidden worksheets remain discoverable |
| Multiple sheets | `ReadAllAsync` | `WriteSheetsAsync` | Row sources are consumed sequentially. Empty worksheets produce no rows |
| Rectangles | `ReadRangeAsync` | No range update API | Fixed-width selected rows include missing rows and cells as null. Reads stop after the last selected row |
| Named ranges | `ReadDefinedNamesAsync` and `ExcelDefinedName.ReadRangeAsync` | No defined-name authoring API | Only static fully absolute sheet-qualified single cells and rectangles can be read as ranges |
| Defined-name metadata | Global and worksheet scopes, hidden flags, raw expressions | No | Unsupported expressions remain available as metadata |
| Values | Text, Boolean, decimal, finite double and null | Supported scalar row values | Missing cells remain null. Inline and shared strings can be read. Writer emits inline strings |
| Formulas | Stored cached results only | No formula evaluation | Formula expressions are not executed. A formula without a cached result yields null |
| Date interpretation | Standard row and range reads retain numeric serials | See scalar writing rules in Excel interchange | See [PR #737](https://github.com/ChrisPulman/ReactiveDB/pull/737) for the separate opt-in temporal APIs |
| Schema evolution | No declared table schema | No | Rows are positional arrays. There is no field identity or schema reconciliation layer |
| Partition discovery | No | No | The adapter does not infer partitions from worksheet names |
| Streaming | Lazy row enumeration | Incremental row sources | Forward-only input is supported through ZIP buffering. Seekable input avoids that buffering. Metadata and shared strings consume memory |
| Cancellation | Supported | Supported | Caller streams remain open after cancellation or failure |
| External relationships and XML DTDs | Rejected | Not emitted | No external resource resolution |

## Reading a defined range

First call `await ExcelWorkbook.ReadDefinedNamesAsync(input, token)` to obtain `ExcelDefinedName` records. Each record exposes `Name`, `Expression`, `Scope` and `IsHidden`. A null `Scope` denotes a workbook-global name. Worksheet scope retains the exact worksheet name.

For a name whose expression is `'O''Brien 2'!$A$1:$B$2`, `TryGetRange(out var sheetName, out var range)` succeeds with the unescaped sheet name `O'Brien 2` and the absolute rectangle `$A$1:$B$2`.

Rewind the seekable input with `input.Position = 0` after discovery. Then enumerate `definedName.ReadRangeAsync(input, token)` with `await foreach` to consume its selected rows. For a forward-only stream, reopen the input before reading the range.

`TryGetRange` returns false and empty outputs for formulas, relative references, leading equals signs, external references, unions and three-dimensional references. Calling the record's `ReadRangeAsync` for an unsupported expression throws `NotSupportedException` before enumeration. It does not evaluate the expression or silently substitute another range.

Defined-name discovery rejects missing names, blank expressions, invalid scope indexes, invalid hidden flags and duplicate names under case-insensitive comparison within the same scope. Discovery validates the workbook relationships and the presence of worksheet parts without reading their cell data. It rejects nested markup inside an expression. Local scope identifies where a name is visible, while the sheet qualifier identifies which sheet supplies the cells.
