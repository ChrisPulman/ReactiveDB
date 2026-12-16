# Text and binary lengths

`length`, `len`, `char_length` and `character_length` count Unicode scalar values in text or elements in a list, including null elements.

`strlen` counts the bytes in the UTF-8 encoding of text. `bit_length` returns eight times this count. `octet_length` counts bytes in a BLOB. These functions return a 64-bit integer and return null for a null input.

```sql
SELECT length('aé😀'), strlen('aé😀'), bit_length('aé😀');
-- 3, 7, 56
```
