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

## Ranking and field selection

`match_bm25(id, query, fields, k, b, conjunctive)` accepts two required positional expressions followed by up to four constant options. Specify the options in signature order or use names after the positional arguments. Both `:=` and `=` are accepted. An option cannot be supplied twice. The document key and search text can vary per row.

```sql
SELECT id,
       fts_main_articles.match_bm25(
           id, 'sensor failure', fields := 'title',
           k := 1.8, b := 0.5, conjunctive := false) AS score
FROM articles
ORDER BY score DESC NULLS LAST, id;
```

A title containing either word matches. An occurrence in the body alone does not. Nonmatches remain in this result with a null score. Use a derived table and `WHERE score IS NOT NULL` to keep only matching rows.

| Option | Default | Effect |
| --- | --- | --- |
| `fields` | `NULL` | Search all indexed fields. A comma-separated list restricts matching and scoring to those columns. Names are case-insensitive. Empty, repeated and unindexed fields are rejected. |
| `k` | `1.2` | Finite nonnegative term saturation parameter. At zero each matched term contributes its inverse document frequency regardless of repetition. |
| `b` | `0.75` | Length normalization between zero and one inclusive. Zero disables length normalization. |
| `conjunctive` | `true` | Adjacent expressions imply AND by default. Set to false for implicit OR. Boolean values and integer 0 or 1 are accepted. Explicit operators and quoted phrases retain their meaning. |

Selected fields are combined in index declaration order. Document lengths, term frequencies and document frequencies are computed over the selected text with the original analyzer. The first restricted search builds a projection of the snapshot. Each immutable index retains at most one restricted projection. Alternating subsets can rebuild it. A new index version starts without a cached projection, and earlier snapshots keep their original results.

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

`stemmer` accepts the quoted values `'porter'`, `'none'`, `'swedish'` and `'norwegian'`, matched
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

### Stopwords from a table

Use `stopwords_table` to capture an application-maintained vocabulary when the index is created. Supply a simple main-schema table name. The relation must have exactly one text column. Each row must contain one non-null word. A multiword string fails the operation. An empty table excludes nothing. The word `none` in a row represents the literal word.

```sql
CREATE TABLE excluded_terms (word VARCHAR);
INSERT INTO excluded_terms VALUES ('the'), ('and'), ('device');
PRAGMA create_fts_index('articles', 'id', 'title', 'body',
                        stopwords_table='excluded_terms', overwrite=1);
```

Creation sees staged changes in the current transaction. The analyzer takes a copy of the distinct terms and applies the same normalization as it does for document text. Updating or dropping the source table leaves the index unchanged. Run the creation command again with `overwrite=1` to refresh the vocabulary. Inline `stopwords` and `stopwords_table` are mutually exclusive. Checkpoints and journal recovery use the captured words without reading the source table.

## Persistence and compatibility

The database persists the index definition and analyzer version.
[Incremental updates](FullTextUpdates.md) maintain postings for changed
documents on writes and during journal replay. Loading a full checkpoint
or replacing the definition rebuilds the index from the table rows.
Older builds without full-text metadata support cannot reopen a file
containing an index definition. Indexed columns form one document, so
a phrase can span column boundaries.

Definitions using the default stemming and stopword settings retain the
existing six-property `"$fts": 1` storage representation. Definitions with
the new analyzer settings use `"$fts": 2`, adding a Boolean `porter` setting
and a `stopwords` string array. Language stemmers use `"$fts": 3`, preserving the format 2 properties and adding `stemmer` (the canonical language name) and `stemmerVersion` (`1`). The separate tokenizer `version` remains `1`.
Recovery validates stored settings and rejects unsupported or malformed
definitions. Older builds that understand only `"$fts": 1` cannot reopen
definitions stored with `"$fts": 2`. Keep compatible backups when a database
must also be opened by an older build.

### Scandinavian analyzers

`stemmer='swedish'` and `stemmer='norwegian'` select independent managed implementations of the published Snowball 2.0 Swedish and Norwegian algorithms. No package, dictionary, native library or runtime code generation is used. The algorithms apply the R1 region (at least three initial characters), longest suffix removal, consonant-pair reduction and final suffix rules. Algorithm revision 1 is pinned to Snowball 2.0; later Snowball changes do not change existing behavior implicitly. Only lowercase letters in the selected language alphabet are eligible; other tokens remain unchanged. Normalization precedes stemming, so use `strip_accents=0` to retain Swedish ä/å/ö and Norwegian å. The default accent folding remains available and is applied consistently to documents, queries and stopwords.

The specification does not prescribe a language catalog. These two explicit selections extend the existing English Porter analyzer. Other language names fail at index creation. See the published [Swedish 2.0 rules](https://github.com/snowballstem/snowball/blob/v2.0.0/algorithms/swedish.sbl), [Norwegian 2.0 rules](https://github.com/snowballstem/snowball/blob/v2.0.0/algorithms/norwegian.sbl) and [Snowball BSD license](https://snowballstem.org/license.html). The code is independently implemented from those algorithm descriptions, using only the published suffix rules.

On checkpoint recovery, indexes are rebuilt from base rows with their persisted analyzer identity; postings from another implementation are never reused. A positive algorithm revision mismatch for a recognized language rebuilds using the installed revision and persists the current revision at the next checkpoint. Malformed revisions and unknown language identities fail with an invalid stored full-text definition diagnostic. Journal replay recreates the named analyzer and applies subsequent mutations with the same rules.

## Search expressions

Documents and query text use the same tokenizer. Letters, digits and
private-use Unicode characters form words, with combining marks continuing a
word. Punctuation, whitespace, symbols and isolated marks separate words.
Normalization uses invariant lowercase and optional accent stripping according
to the index settings, followed by optional Porter stemming and stopword
filtering as described above.

Double quotes denote a phrase. Uppercase `NOT`, `AND` and `OR` are Boolean
operators in that precedence order. Adjacent expressions imply `AND` by default, and
parentheses group expressions. The SQL search argument
`'"red fox" OR (hare AND NOT brown)'` finds the phrase or a document with
`hare` but without `brown`. Invalid or empty search expressions, unbalanced
parentheses and unterminated phrases raise a format error. Expression nesting
and syntax tree height are limited to 64.
