# Quoted identifiers

Write a name in double quotes when it has spaces, dots, punctuation or a leading digit, or when it is a keyword. Double a quote inside the name.

```sql
CREATE TABLE "order items" ("item id" INTEGER PRIMARY KEY, "select" VARCHAR, "say ""hi""" INTEGER);
CREATE INDEX "by label" ON "order items" ("select");
INSERT INTO "order items" VALUES (1, 'a', 2);
UPDATE "order items" SET "select" = 'b' WHERE "item id" = 1;
SELECT o."select" FROM "order items" AS o ORDER BY o."item id";
```

Quoted names work for schemas, tables, temporary tables, views, columns, keys, indexes, constraints, common table expressions and aliases. They work in `CREATE`, `ALTER`, `DROP`, `INSERT`, `UPDATE`, `DELETE`, `MERGE`, `TRUNCATE`, `RETURNING`, `COPY`, `EXPORT DATABASE`, `IMPORT DATABASE`, `DESCRIBE` and `SUMMARIZE`. Results, catalog relations, exported files and errors show the name as it was written.

Matching ignores case, also inside quotes. `"Item"` and `item` are the same column, and the catalog keeps the case of the definition. `"a.b"` is one name. `"a"."b"` is table `b` in schema `a`. An empty name raises `FormatException`.

## Aliases

The target of a change accepts an alias, with or without `AS` and quotes:

```sql
DELETE FROM items x WHERE x.id = 1;
INSERT INTO items x VALUES (1, 5) ON CONFLICT (id) DO UPDATE SET qty = x.qty + excluded.qty;
SELECT "x".id FROM items "x";
```

`DELETE FROM items WHER` is an error, because an alias there would delete every row. Without a `WHERE` or `USING` clause, `DELETE` rejects a bare alias that is within one edit of `WHERE`, `USING` or `RETURNING`, or that has the letters of `WHERE` or `USING` in another order. Other aliases such as `x` or `w` work. To use a rejected word as an alias, write `AS` before it: `DELETE FROM items AS here`.

## Order of grouped results

`ORDER BY` accepts a group key or an aggregate that the result renames or leaves out. The extra value is not part of the result:

```sql
SELECT region AS label FROM sales GROUP BY region ORDER BY region;
SELECT sum(amount) AS total FROM sales GROUP BY region ORDER BY region;
```

With `DISTINCT` the term must be in the result.

## Missing tables

A statement that names a missing table or view raises `KeyNotFoundException` with the name, for example `Unknown table 'no such'.` A foreign key to a missing table raises `FormatException` with the name of that table.

## Storage

A name that is an ordinary word is stored as before. Any other name is stored as a reversible word: `_ʺ` (U+02BA), then its letters, digits and underscores, with each other UTF-16 unit as `ʺ` and four hexadecimal digits. This word is visible only in the names of exported data files. The catalog then uses checkpoint payload version 8 and journal payload version 7, which earlier releases reject with [the version in the message](forward-version-rejection.md). Files without such names keep their earlier versions.

## Limits

- Names of sequences, macros and types must be ordinary words.
- `DROP INDEX` takes the index name without a schema.
- `CREATE TABLE AS` cannot store a structure whose field name is not an ordinary word.
