# CSV header dictionaries

CsvDictionaries.ReadAsync consumes the first record as ordinal column names. Names must be nonempty and unique; each data record must have exactly the header width. Empty input yields no dictionaries. Values preserve CSV null and quoted empty-string semantics.

CsvDictionaries.WriteAsync takes explicit ordered headers and requires each dictionary to contain exactly those ordinal keys. It returns the data record count excluding the emitted header. Both methods accept CsvOptions and cancellation and leave streams open. Export is streaming and may write earlier records before a later validation error.

Header width and quoting follow RFC 4180 section 2: https://www.rfc-editor.org/rfc/rfc4180.html#section-2 . Existing Csv array APIs continue to treat headers as ordinary data.
