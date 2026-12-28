# Regex predicates

regexp_matches(text, pattern [, options]) searches for a match. regexp_full_match requires the entire input to match. Null operands return null. Options c, i and l select case-sensitive, case-insensitive and literal matching. The last c or i flag determines case sensitivity.

The managed interpreter supports anchors, character classes, groups, alternation and repetition. It limits patterns to 512 characters, inputs to 4096 characters and evaluation to 100,000 operations. Excessive complexity and unsupported syntax or options raise FormatException.

Patterns and inputs consist of whole Unicode characters. A character outside the basic plane, such as an emoji, matches one `.`, can be a class member or an end of a range, and takes a quantifier as a whole. `regexp_extract`, `regexp_extract_all`, `regexp_replace` and `regexp_split_to_array` follow the same rule.

```sql
SELECT regexp_matches('😀', '^.$') AS one_character, regexp_matches('😁', '[😀-😂]') AS in_range;
-- true, true
```
