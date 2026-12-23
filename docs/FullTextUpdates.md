# Maintaining SQL full-text indexes

A SQL full-text index follows the table version that owns it. Inserts add
documents, updates replace the affected documents, and deletes remove their
terms and positions. Ordinary indexed writes maintain the posting index from
the changed rows instead of rebuilding postings for every table row.

Create the index once, then use normal SQL mutations. No separate refresh
command is required after a successful write. The existing index definition
continues to determine the document key, text columns and analyzer settings.
See [SQL full-text search](SqlFullText.md) for index creation and search syntax.

```sql
CREATE TABLE articles (id INTEGER PRIMARY KEY, body VARCHAR);
INSERT INTO articles VALUES
    (1, 'red fox'),
    (2, 'blue fox'),
    (3, 'quiet owl');
PRAGMA create_fts_index('articles', 'id', 'body');

UPDATE articles SET body = 'red hare' WHERE id = 1;
DELETE FROM articles WHERE id = 2;
INSERT INTO articles VALUES (4, 'bright fox');

SELECT id, body, fts_main_articles.match_bm25(id, 'fox') AS score
FROM articles
WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL
ORDER BY score DESC, id;
```

The final query returns document 4. Document 1 no longer contains `fox`, and
document 2 has been deleted. A document whose text is null contributes no
terms. An update removes its previous postings before adding its replacement
text, so old terms do not remain searchable.

## Transactions and snapshots

Table changes and their full-text index changes are published together.
Invalid document keys, duplicate document keys or canceled index maintenance
do not publish a partially updated index. Document keys remain required to
be non-null and unique, even when they are not the table's primary key.
Changing a document key removes the old indexed identity and adds the new one.

Within a transaction, later searches use its staged table and index version.
Commit makes the surviving changes visible to new database snapshots.
Rollback restores the earlier table and index state. Savepoint rollback also
undoes the corresponding full-text changes.

```sql
BEGIN;
SAVEPOINT before_edit;
UPDATE articles SET body = 'bright hare' WHERE id = 4;
ROLLBACK TO before_edit;
RELEASE before_edit;
COMMIT;

SELECT id, fts_main_articles.match_bm25(id, 'fox') AS score
FROM articles
WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL
ORDER BY score DESC, id;
```

Run transaction scripts through `ExecuteBatchAsync`. In this example,
document 4 still matches `fox` after commit because the update was rolled
back to the savepoint.

An already captured `DatabaseSnapshot` keeps its earlier rows and index.
Acquire a new `database.Current` snapshot when a reader should see a committed
change. A reader using the old snapshot does not switch to the new corpus
partway through its search. Retaining old snapshots also retains the state
needed by those readers.

## Scores after a change

Incremental posting maintenance does not freeze relevance scores. BM25 uses
corpus-wide information, including document counts, average document length
and the number of documents containing each query term. A write can therefore
change the score of an untouched matching document, including when the changed
document itself does not match the query.

Run the search again against the desired snapshot to obtain current scores.
Keep `ORDER BY score DESC` explicit and add a document-key tie-breaker for
deterministic ordering among equal scores. Do not use an earlier score as a
durable ranking or pagination position across writes.

## Recovery and limits

The initial build analyzes all rows. A write that only changes unindexed
columns retains the prior postings. When the journal contains row changes
and the definition is unchanged, replay applies those changes to the prior
index. Loading a full checkpoint or replacing the index definition rebuilds
postings from the stored rows.

The index stores positional information in memory. Readers can keep old
versions alive by retaining their database snapshots. Release references to
snapshots once the corresponding queries finish.
