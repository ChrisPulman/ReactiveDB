# Binary storage

Use `BLOB` for arbitrary bytes. `BINARY`, `VARBINARY` and `BYTEA` are aliases.

```sql
CREATE TABLE documents (id BLOB PRIMARY KEY, parts BLOB[]);
INSERT INTO documents VALUES (BLOB '\x01', [BLOB 'A\x00', NULL, BLOB '\xFF']);
SELECT parts[1] AS payload FROM documents WHERE id = BLOB '\x01';
```

A binary literal accepts ASCII and `\xHH` byte escapes. Use `encode(text)` for Unicode text. A malformed escape raises a format error in a literal or strict cast. `TRY_CAST` returns null for invalid input. Casting a BLOB to VARCHAR produces escaped ASCII, preserving every byte.

Stored values use the immutable `ReactiveDB.Blob` type. Read its `Bytes` span directly, or use `Bytes.ToArray()` for an independent mutable copy. ReactiveDB copies mapped byte arrays into owned storage when creating a SQL table. Primary keys, equality and ordering use the byte contents. Journal replay and checkpoints preserve binary data, including empty values, embedded zeroes and lists with nulls.
