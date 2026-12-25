# SQL strings and per-row calendar series

## Quoting literal text

Use dollar delimiters for fixed text that contains quotes or SQL punctuation. The body ends at the first exact match for the opening delimiter. Use a tag if the text contains `$$`. Tags are case-sensitive ASCII identifiers beginning with a letter or underscore and continuing with letters, digits or underscores.

```sql
SELECT $msg$device's log; -- offline /* 12 */ $$ $msg$ AS message;
SELECT $$first line
second line$$ AS payload;
SELECT E'first line\nsecond line\t\u00B0C' AS reading;
```

Dollar strings preserve backslashes and line endings. Use `||` to concatenate a dollar string with another string. In an `E'...'` or `e'...'` string, write an apostrophe as `''` or `\'`. Use `\\` for a backslash. The scanner recognizes newline, carriage return, tab, backspace and form feed via `\n`, `\r`, `\t`, `\b` and `\f`. Use two hexadecimal digits after `\x`, four after `\u`, or eight after `\U`. One to three octal digits are accepted up to `\377`. Octal and two-digit escapes represent individual characters in U+0000 through U+00FF. Invalid Unicode scalars and incomplete numeric escapes raise `FormatException`.

Single-quoted segments separated by whitespace containing a newline form one string. Comments may appear between segments, and a newline inside a block comment also qualifies. Escape strings are expanded before the segments are joined, so each `E` segment interprets its own escapes. The following expressions both produce `ab`.

```sql
SELECT 'a' -- comment
       'b';
SELECT E'\x61' /* comment
                  continues */ 'b';
```

Same-line adjacent quoted segments such as `'a' 'b'` are rejected with `FormatException`, including when a same-line comment separates them. Dollar-quoted strings cannot be joined by adjacency even across a newline. Use `||` explicitly when a dollar string is involved.

The batch splitter and parameter lexer treat semicolons, comment markers and placeholder names inside these strings as data. For example, `SELECT $$?; $1$$ AS label, ? AS id` has one positional parameter. Bind external input with parameters. Never construct a dollar delimiter around untrusted input.

## Calendar series per input row

Supply a date or timestamp expression for each endpoint and an interval for the step. Calendar arithmetic can be selected from the types of three preceding input columns, so the series call does not need temporal keywords in its arguments.

```sql
SELECT t.n, g.i, g.p
FROM (VALUES (1, DATE '2024-01-01', DATE '2024-01-02', INTERVAL 1 DAY),
             (2, DATE '2024-02-01', DATE '2024-02-03', INTERVAL 1 DAY)) t(n,a,b,s)
CROSS JOIN generate_series(t.a,t.b,t.s)
WITH ORDINALITY g(i,p)
ORDER BY t.n,g.p;
```

The first input produces two timestamps and the second produces three. Ordinality starts at one for each input. Replace `generate_series` with `range` to exclude the stop and get one and two timestamps respectively.

For descending intervals use a negative step. Zero or mixed-sign steps raise `FormatException`. Null bounds or a step pointing away from the stop produce an empty series. Use `LEFT JOIN LATERAL ... ON TRUE` to keep such inputs with null output columns. Each scan reads its own bounds and streams results without building a list of timestamps.

## Repeating values per input row

Use `FROM repeat(value, count)` to stream copies of a single value. Both arguments can reference preceding inputs. For example, this query expands device labels into sampling slots.

```sql
SELECT d.label, r.slot, r.reading
FROM (VALUES ('north', 2), ('south', 0)) d(label, slots)
LEFT JOIN LATERAL repeat(upper(d.label), d.slots)
    WITH ORDINALITY r(reading, slot) ON TRUE
ORDER BY d.label, r.slot;
```

The north device yields slots 1 and 2 with the same reading. The south device has no slots, so the left join preserves it with two null fields. Numbering restarts per scan, before filters. The value is evaluated once per scan, including for volatile expressions. A null value yields null copies. A null or zero count yields no rows. Counts must be nonnegative integers that fit in a signed BIGINT.

Use `SELECT repeat('a', 3)` to concatenate text into one string. Use `FROM repeat_row(1, 'a', num_rows=3)` for several constant fields.
