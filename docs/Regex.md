# Regex predicates

regexp_matches(text, pattern [, options]) searches for a match. regexp_full_match requires the entire input to match. Null operands return null. Options c, i and l select case-sensitive, case-insensitive and literal matching. The last c or i flag determines case sensitivity.

The managed interpreter supports anchors, character classes, groups, alternation and repetition. It limits patterns to 512 characters, inputs to 4096 characters and evaluation to 100,000 operations. Excessive complexity and unsupported syntax or options raise FormatException.

Multiline options and regex extraction and regex replacement are not implemented yet.
