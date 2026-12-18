# Binary sort keys

`create_sort_key(value, 'ASC NULLS LAST', ...)` produces a BLOB whose byte order follows the specified column order. Each value needs an explicit `ASC` or `DESC` qualifier followed by `NULLS FIRST` or `NULLS LAST`; qualifiers are case insensitive.

Columns are compared in argument order. Null placement is independent of direction, and string and binary prefixes retain their normal ordering. Supported scalars include numbers, text, BLOB, Boolean, dates, timestamps, time, durations and calendar intervals. Unsupported structured values and invalid qualifiers raise an error.

The binary representation is an implementation detail and should be regenerated when software versions change.
