# SQL full-text search

Create an index over one or more text columns, naming the table and document ID
column first. Search scores are available through the index-scoped
`fts_main_<table>.match_bm25` function. The current SQL interface targets tables in the main schema with
simple identifiers. Document keys must be unique and non-null. Use `'*'`
as the only field argument to select every text column except the key.
Null text contributes no terms.

```sql
PRAGMA create_fts_index('articles', 'id', 'body', 'title');

SELECT id, fts_main_articles.match_bm25(id, 'fox') AS score
FROM articles
WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL
ORDER BY score DESC, id;

PRAGMA drop_fts_index('articles');
```

`match_bm25` returns a relevance score for a match and SQL NULL for a
nonmatch. Ordering by score is explicit. Add a tie-breaker when a stable
result order matters. The score uses BM25 with `k1 = 1.2` and `b = 0.75`.

The optional `overwrite=1` replaces an existing definition. The default
analyzer lowercases and strips accents. Set `lower=0` or `strip_accents=0`
when creating the index to disable either behavior.

```sql
PRAGMA create_fts_index('articles', 'id', 'body', 'title',
                        overwrite=1, lower=0, strip_accents=0);
```

The index definition and analyzer version are persisted. The search index is
rebuilt from table rows to remain current as the table changes and after
recovery. Each indexed write statement rebuilds the complete posting index for the table. Batch related writes where possible. Older builds that lack full-text metadata support cannot reopen a file containing an index definition. Indexed columns are analyzed as one document, so a phrase can span
column boundaries.

## Search expressions

Documents and query text use the same tokenizer. Letters, digits and
private-use Unicode characters form words, with combining marks continuing a
word. Punctuation, whitespace, symbols and isolated marks separate words.
Normalization uses invariant lowercase and optional accent stripping according
to the index settings. There is no stemming in this analyzer.

Double quotes denote a phrase. Uppercase `NOT`, `AND` and `OR` are Boolean
operators in that precedence order. Adjacent expressions imply `AND`, and
parentheses group expressions. The SQL search argument
`'"red fox" OR (hare AND NOT brown)'` finds the phrase or a document with
`hare` but without `brown`. Invalid or empty search expressions, unbalanced
parentheses and unterminated phrases raise a format error. Expression nesting
and syntax tree height are limited to 64.
