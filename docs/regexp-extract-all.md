# Regular expression extraction lists

`regexp_extract_all(text, pattern[, group[, flags]])` returns non-overlapping matches as a list. Group zero selects the whole match; groups one through nine select captures. Null arguments return null. Flags include case sensitivity (`c`, `i`). Invalid patterns, flags and out-of-range group indices raise a format error. Evaluation uses bounded managed pattern traversal with a 4,096 UTF-16 code unit input limit.
