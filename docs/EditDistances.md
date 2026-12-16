# Edit distances

`levenshtein(a,b)` and `editdist3(a,b)` count insertions, deletions and substitutions. `damerau_levenshtein(a,b)` also counts adjacent transpositions. `hamming(a,b)` and `mismatches(a,b)` count unequal positions and require equal-length strings.

Each function compares Unicode scalar values, respects case and returns a 64-bit integer. A null argument produces null.

For long strings, Levenshtein keeps a single row of edit costs. The unrestricted
Damerau calculation uses a full matrix of 32-bit costs, so doubling both input
lengths roughly quadruples its memory requirement.

```sql
SELECT levenshtein('kitten','sitting'), damerau_levenshtein('CA','ABC');
-- 3, 2
```
