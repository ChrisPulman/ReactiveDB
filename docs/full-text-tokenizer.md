# Full-text tokenization

The internal FullTextTokenizer applies the same rules to document and query strings. Configuration version 1 supports invariant lowercase, canonical decomposition with optional combining-mark removal, and normalized ordinal stopwords. The stopword collection is copied at construction.

Tokens contain normalized text, original UTF-16 offset and length, and zero-based word position. Removed stopwords leave position gaps. Letters, digits, and private-use scalars form words; combining marks continue an existing word. Punctuation, whitespace, symbols and isolated marks separate words. Supplementary scalars preserve their original two-code-unit bounds.

Canonical normalization uses managed tables. Character classification and invariant lowercase follow the target runtime Unicode tables; configuration version 1 does not promise identical classification across runtime Unicode upgrades. Invalid UTF-16 is treated as replacement characters and separates words. Cancellation is checked before work and for each source scalar. This component does not interpret query grammar or rank results.

The Unicode microbenchmark materializes a multilingual document including decomposed marks and supplementary characters, with and without normalized stopwords. A local .NET 10 ShortRun (three measured iterations, in-process, i7-12650H) measured 6.588 us without filtering and 5.697 us with filtering; both allocated 11.62 KB per document. Shared-machine timing uncertainty was high; allocation is the useful baseline. Token normalization allocates independently of whether a word is subsequently filtered.
