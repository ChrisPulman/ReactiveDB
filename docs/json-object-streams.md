# Whole JSON document streams

`stream.QueryJsonObjectsAsync(maxObjectBytes, sql, cancellationToken)` exposes one
validated JSON text value per row in the `json` column. Select from
`read_json_objects('input')` for top-level array elements or consecutive JSON
values, or `read_ndjson_objects('input')` for one complete value per line.
Objects, arrays, strings, numbers, booleans and JSON null are preserved as JSON
text. Use `json_extract_string(json, '$.field')` in projections and filters.

The caller owns the readable UTF-8 stream. Enumeration, cancellation, parse
failure and early disposal leave it open. Input can split UTF-8 characters at
any byte boundary. Each value is buffered within the explicit byte limit;
NDJSON applies the limit to the complete line, excluding LF. Malformed input,
blank NDJSON lines, invalid UTF-8, lone surrogate escapes and oversized values
throw `JsonException`. An encoding error names the byte offset.
Reads use bounded blocks with cancellation checks while consuming each block.
A lexical scanner tracks strings, escapes and nesting, then validates each
completed value once rather than reparsing its prefixes.
The API uses the existing SQL query engine and does not infer object columns.
