# SQL pathname functions

`parse_path` splits paths into immutable components, preserving a leading root separator and ignoring repeated or trailing separators. `parse_dirname` returns the first directory; `parse_dirpath` returns the path before its final separator. `parse_filename` optionally removes the final extension.

All functions accept `both_slash` (default), `forward_slash`, `backslash`, or `system` separators. Filename also accepts a Boolean extension option before the separator. Null paths return null; null options use defaults.
