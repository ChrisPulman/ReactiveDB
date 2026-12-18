# Indexed full-text expressions

`FullTextExpressionIndex` builds an immutable corpus from unique keys and text using a shared `FullTextTokenizer`. It consumes `FullTextQueryNode` expressions without SQL integration.

Terms and phrases use positional BM25 postings. Word positions survive stopword removal, so adjacent words and words separated by excluded terms remain distinct. AND intersects matches, OR unions matches, and NOT complements against all supplied keys, including empty documents. Positive subtree scores add; negation contributes zero. Results sort by descending relevance, preserving source order for ties.

Construction and search require explicit cancellation tokens. BM25 parameters use the posting index validation rules. Empty analyzed queries match no documents; their negation matches the entire corpus.
