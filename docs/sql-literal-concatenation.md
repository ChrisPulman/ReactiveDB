# Adjacent string literals

SQL single-quoted strings separated by whitespace containing a CR or LF form one string:

```sql
SELECT 'hello, '
       'world' AS greeting;
SELECT 'it''' /* continuation
                comment */ 's fine' AS message;
```

The results are `hello, world` and `it's fine`. Each segment uses the usual doubled single quote escape; backslashes remain literal characters. Empty segments and Unicode text are preserved. The same syntax works inside scalar expressions, VALUES rows, and column defaults.

Line comments and nested block comments count as whitespace. A line break must occur between segments, including inside a block comment. Same-line whitespace alone does not concatenate strings. Malformed strings and unclosed comments keep their existing errors.

Comment normalization preserves statement length and CR/LF positions. The scalar token spans all joined segments, so following tokens retain their original offsets. `SqlLiteralConcatenationBenchmarks` measures single-string decoding, multiple segments, and query binding.
