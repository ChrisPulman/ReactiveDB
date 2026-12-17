# Unicode text functions

`nfc_normalize(text)` returns text in Unicode normalization form C. `strip_accents(text)` canonically decomposes text, removes combining marks, and recomposes the remainder. Distinct letters such as `ø`, `ł`, and `ß` are preserved. Both functions return NULL for NULL input and require one text argument.

```sql
SELECT strip_accents('mühleisen'), nfc_normalize('é');
-- muhleisen, é
```
