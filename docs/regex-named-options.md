# Named regular expression extraction options

`regexp_extract(text, pattern, ['first', 'second'], options)` returns a struct
containing the first capture groups. Unmatched patterns and optional groups
produce empty strings. Null text, pattern, selection, or options return null.

Options include `i` and `c` for case sensitivity, `l` for literal matching,
`s` to let dots match newlines, and `m`, `n`, or `p` for newline sensitive
matching. Later case and newline options override earlier options.

Example: `regexp_extract('A', '(a)', ['letter'], 'i')` returns
`{'letter': 'A'}`. Names must be nonempty, unique strings and cannot outnumber
the pattern's captures.
