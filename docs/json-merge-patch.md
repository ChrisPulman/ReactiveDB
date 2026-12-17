# JSON merge patches

`json_merge_patch(document, patch[, ...])` applies patches from left to right. Object members in a patch replace or recursively merge matching members; a JSON `null` member removes its key. Arrays and other non-object patches replace the current value. If the current value is not an object, the next patch replaces it as a whole.

Invalid JSON, non-string inputs, and fewer than two arguments raise `FormatException`.

SQL `NULL` resets the current value. A subsequent non-NULL patch becomes the current value unchanged; a final SQL `NULL` produces SQL `NULL`. This differs from the JSON text `null`, which is a JSON value.

```sql
SELECT json_merge_patch('{"user":{"name":"Ada","old":true}}',
                        '{"user":{"old":null,"active":true}}');
-- {"user":{"name":"Ada","active":true}}
```
