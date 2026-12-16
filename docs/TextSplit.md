# Text splitting

Use string_split(text, delimiter), str_split, string_to_array or split to obtain a read-only list. Delimiters match ordinal text. Empty delimiters separate Unicode scalar values. Null input returns null, and a null delimiter returns the complete input as one field.

split_part(text, delimiter, position) returns a one-based field. Negative positions count from the end. Missing fields and position zero return an empty string. Null operands return null.
