# Automatic CSV reader queries

`reader.QueryCsvAutoAsync(sql, schema, cancellationToken)` binds `read_csv_auto('input')` to a caller-owned text reader. Converters supply the typed projection. Unquoted empty fields remain null and bypass conversion; quoted empty fields remain empty strings.

Detection buffers at most 65,536 characters and replays them before continuing the reader. Fragmented and nonseekable readers are supported and left open. Comma, semicolon, tab and pipe separators and doubled single or double quotes are supported. The first record is a header when its values match the ordered schema keys; otherwise schema keys provide the header. All-string ambiguous input should use the explicit dialect API when this rule does not express the intended header.

Oversized first records are unsupported. SQL paths, source options, alternate escapes, comments and skipped preambles are unsupported. Existing `QueryCsvAsync` behavior is unchanged.
