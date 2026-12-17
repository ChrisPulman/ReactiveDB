# Regular expression extraction

REGEXP_EXTRACT(text, pattern, group, flags) returns the first selected capture, or an empty string when no match exists. The default group is zero. Null arguments produce null. Flags i and c control case sensitivity; l treats the pattern as literal text. A list of unique field names selects successive capture groups as a struct.
