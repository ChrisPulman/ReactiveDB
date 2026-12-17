# CSV differential reproduction

CsvDifferentialTests uses seed 28922, 40 records per delimiter (comma, semicolon, pipe, tab), 1–12 columns and fragments of 1–7 UTF-16 characters. The finite value corpus includes null, empty text, delimiters, quotes, CR/LF, spaces and Unicode including surrogate pairs. An independent always-quoted encoder supplies the reader oracle; writer output is reparsed with single-character fragments and compared to the original record. Four malformed quoting cases must throw FormatException.

Quoting and doubled-quote rules follow [RFC 4180 section 2](https://www.rfc-editor.org/rfc/rfc4180#section-2). Null and configurable delimiters follow the ReactiveDB dialect.
