# Binary SQL functions

Use `encode(text)` to produce a UTF-8 BLOB and `decode(bytes)` to read UTF-8 text. Both reject malformed encoding. `octet_length(bytes)` returns the byte count.

`to_base64(bytes)` and its `base64` alias return encoded text. `from_base64(text)` returns a BLOB and rejects malformed input.

The `||` operator combines binary operands into an independent BLOB. These functions and the operator propagate SQL null.

```sql
SELECT decode(encode('hello') || encode(' world'));
SELECT base64(BLOB 'hi'), octet_length(from_base64('aGk='));
```

The first query returns `hello world`. The second returns `aGk=` and `2`.

Binary results use [immutable BLOB values](BlobStorage.md). For code that previously expected a byte array, read `((Blob)row["payload"]!).Bytes` or call `.ToArray()` on that span for a mutable copy.
