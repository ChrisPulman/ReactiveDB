# Text splitting

Use string_split(text, delimiter), str_split, string_to_array or split to obtain a read-only list. Delimiters match ordinal text. Empty delimiters separate Unicode scalar values. A null input or delimiter returns null.

split_part(text, delimiter, position) returns a one-based field. Negative positions count from the end. Missing fields return an empty string. Position zero is an error. Null operands return null.
