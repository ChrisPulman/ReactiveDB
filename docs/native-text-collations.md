# Native text collation core

SqlCollation.Parse binds BINARY (C/POSIX), NOCASE, NOACCENT and NFC. Names are case insensitive. NOCASE can combine with one normalization policy in either order. Unsupported names, duplicate operators and conflicting explicit policies fail binding.

Compare, Equals and GetHashCode share a transformed UTF8 key. Null sorts before text; hashing null rejects the argument. Binary ordering compares UTF8 bytes, including supplementary characters. SQL integration should retain nullable descriptors until SqlCollation.Resolve binds both operands.

Normalization uses Unicode canonical decomposition and removes nonspacing marks for NOACCENT; NFC uses canonical composition. NOCASE uses invariant lowercase. These policies have no regional sorting dependencies. Canonical normalization uses managed Unicode tables and also works in invariant globalization mode. Focused comparison tests pass in that mode on both target frameworks.
