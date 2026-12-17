# JSON lines

JsonLines.ReadAsync and WriteAsync stream UTF-8 records using explicit JsonTypeInfo metadata. Streams remain open. Reads accept LF, CRLF and a final unterminated record; blank or malformed records throw JsonException. maxRecordBytes bounds the read buffer per record. Writes require compact metadata and append LF. Cancellation propagates through stream operations.

Format reference: https://jsonlines.org/
