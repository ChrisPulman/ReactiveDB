# Regular expression replacement

`regexp_replace(text, pattern, replacement[, flags])` replaces the first match.
Use `g` for all nonoverlapping matches, `i` for case insensitive matching,
`c` for case sensitive matching, and `l` for literal patterns.
Replacement strings support `\0` through `\9` capture references and `\\`
for a literal backslash. Invalid escapes or missing captures raise a format
error when expanded. Null arguments yield null. Empty matches advance over
one Unicode scalar to ensure termination. Matching uses the bounded managed
pattern interpreter and requires no runtime code generation.
