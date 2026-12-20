# Native text collation core

SqlCollation.Parse binds BINARY (C/POSIX), NOCASE, NOACCENT and NFC. Names are case insensitive. NOCASE can combine with one normalization policy in either order. Unsupported names, duplicate operators and conflicting explicit policies fail binding.

Compare, Equals and GetHashCode share a transformed UTF8 key. Null sorts before text; hashing null rejects the argument. Binary ordering compares UTF8 bytes, including supplementary characters. SQL integration should retain nullable descriptors until SqlCollation.Resolve binds both operands.

Normalization uses Unicode canonical decomposition and removes nonspacing marks for NOACCENT; NFC uses canonical composition. NOCASE uses invariant lowercase. These policies have no regional sorting dependencies. Canonical normalization uses managed Unicode tables and also works in invariant globalization mode. Focused comparison tests pass in that mode on both target frameworks.

## Joins over derived columns

A derived column keeps its comparison policy when a join references it
through a qualified name, a renamed view column or a preceding join.
For example, this join returns the original spellings `É` and `e`.

```sql
SELECT l.k AS original, r.k AS matched
FROM (SELECT 'É' COLLATE nocase.noaccent AS k) l
JOIN (SELECT 'e' AS k) r ON l.k = r.k;
```

The join evaluates its predicate with the declared collation. A direct
ordinal key lookup would miss matches whose stored spellings differ.
