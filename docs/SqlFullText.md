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

## Analyzer options

Stemming and stopword filtering are opt-in. The defaults are
`stemmer='none'` and no stopwords. Both settings apply to indexed documents
and query terms.

```sql
CREATE TABLE documents (id INTEGER PRIMARY KEY, body VARCHAR);
INSERT INTO documents VALUES
    (1, 'The cats are running'),
    (2, 'A cat runs');

PRAGMA create_fts_index('documents', 'id', 'body',
                        stemmer='porter', stopwords='the a are');

SELECT id, fts_main_documents.match_bm25(id, 'cats AND running') AS score
FROM documents
WHERE fts_main_documents.match_bm25(id, 'cats AND running') IS NOT NULL
ORDER BY score DESC, id;
```

Both documents match because the analyzer reduces `cats` to `cat` and
`running` and `runs` to `run`. Exact scores depend on the indexed documents.

`stemmer` accepts only the quoted values `'porter'` and `'none'`, matched
without case sensitivity. Porter uses the original 1980 algorithm with
the `ABLI` to `ABLE` rule and without a `LOGI` rule. It operates only on
normalized tokens longer than two characters containing lowercase ASCII
letters `a` through `z`. It is not a multilingual or dictionary-based
stemmer. With `lower=0`, uppercase and mixed-case tokens do not meet that
condition. With `strip_accents=0`, tokens retaining combining marks also
remain unstemmed.

`stopwords` is one quoted string of whitespace-separated individual words.
Use `stopwords=''` or `stopwords='none'` for an empty list. Words use the
tokenizer's Unicode letter, digit and private-use characters, with combining
marks continuing a word. Punctuation, embedded quotes, commas and parentheses
are not accepted in this list. Invalid settings raise a format error during
index creation. Repeated words are accepted and have no additional effect.

Stopword entries undergo the same case normalization, accent stripping and
optional stemming as document and query terms. With the default accent
stripping, `stopwords='café'` also excludes `cafe`. With Porter enabled,
`stopwords='running'` also excludes terms that normalize to `run`.

Filtering and stemming retain original word positions and character offsets.
Removing a stopword does not make the surrounding document words adjacent
for phrase matching. These options do not change Boolean operator syntax or
provide fuzzy, substring or language-detection search.

## Persistence and compatibility

The index definition and analyzer version are persisted. The search index is
rebuilt from table rows to remain current as the table changes and after
recovery. Each indexed write statement rebuilds the complete posting index for the table. Batch related writes where possible. Older builds that lack full-text metadata support cannot reopen a file containing an index definition. Indexed columns are analyzed as one document, so a phrase can span
column boundaries.

Definitions using the default stemming and stopword settings retain the
existing six-property `"$fts": 1` storage representation. Definitions with
the new analyzer settings use `"$fts": 2`, adding a Boolean `porter` setting
and a `stopwords` string array. The separate tokenizer `version` remains `1`.
Recovery validates stored settings and rejects unsupported or malformed
definitions. Older builds that understand only `"$fts": 1` cannot reopen
definitions stored with `"$fts": 2`. Keep compatible backups when a database
must also be opened by an older build.

## Search expressions

Documents and query text use the same tokenizer. Letters, digits and
private-use Unicode characters form words, with combining marks continuing a
word. Punctuation, whitespace, symbols and isolated marks separate words.
Normalization uses invariant lowercase and optional accent stripping according
to the index settings, followed by optional Porter stemming and stopword
filtering as described above.

Double quotes denote a phrase. Uppercase `NOT`, `AND` and `OR` are Boolean
operators in that precedence order. Adjacent expressions imply `AND`, and
parentheses group expressions. The SQL search argument
`'"red fox" OR (hare AND NOT brown)'` finds the phrase or a document with
`hare` but without `brown`. Invalid or empty search expressions, unbalanced
parentheses and unterminated phrases raise a format error. Expression nesting
and syntax tree height are limited to 64.
