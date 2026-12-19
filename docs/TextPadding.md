# Text padding, repetition and translation

`lpad(text, count, padding)` and `rpad(text, count, padding)` cycle the padding
until the result contains the requested number of Unicode scalar values.
Both truncate longer inputs on the right. Nonpositive lengths return empty
text. An empty padding string raises `FormatException` when expansion is required.

`repeat(value, count)` accepts text, a blob or a list. Nonpositive counts
produce an empty result of the input kind. Binary results are immutable blobs
and list results are read-only. Output lengths must fit the corresponding
managed string or array. `repeat`, `lpad` and `rpad` check the result length
before allocating and raise `OverflowException` when it is too large.

`translate(text, source, target)` replaces each source character with the
corresponding target character. It removes source characters without a target.
When a source character appears twice, its first position determines the result.

All four functions return null if any argument is null.

```sql
SELECT lpad('x', 4, '😀b'), rpad('z', 2, '😀ba');
-- '😀b😀x', 'z😀'

SELECT repeat([1,2], 2), translate('abc', 'ac', 'x');
-- [1, 2, 1, 2], 'xb'
```
