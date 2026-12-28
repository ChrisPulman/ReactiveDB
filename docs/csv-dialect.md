# CSV dialects

Pass an immutable CsvOptions to Csv.ReadAsync or Csv.WriteAsync to select a delimiter and quote character. Defaults retain comma delimiters and double quotes. Quotes inside quoted text are doubled. Empty unquoted fields represent null; quoted empty fields represent empty strings. Delimiters and quotes must be distinct non-surrogate characters. Control characters are rejected except tab delimiters. Record terminators remain CR, LF or CRLF for reading and LF for writing.

The readers of UTF-8 files and streams reject invalid bytes with `FormatException`. The message names the byte offset, the record and the field, for example `Invalid UTF-8 (byte offset 8) at CSV record 2, field 2.` A `TextReader` that the caller supplies uses its own encoding.
