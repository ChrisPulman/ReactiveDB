# CSV escape characters

CSV can use a separate character to escape the quote and the escape character
inside quoted fields. The default escape is the selected quote, so the usual
double-quote dialect represents an embedded quote by doubling it. When no
escape is specified and the quote changes, the escape follows the final quote
setting regardless of option order.

Use the four-argument `CsvOptions` constructor for managed readers and
writers. For example, with comma as delimiter, double quote as quote, and
`!` as escape, `!"` represents a quote and `!!` represents one exclamation
mark inside a quoted field:

```csharp
using System;
using System.IO;
using System.Threading;
using ReactiveDB;

var options = new CsvOptions(',', '"', "NULL", '!');
using var input = new StringReader("\"a!\"b!!c\",literal!x\n");
await foreach (var row in Csv.ReadAsync(input, options, CancellationToken.None))
{
    Console.WriteLine(row[0]); // a"b!c
    Console.WriteLine(row[1]); // literal!x
}
```

With a distinct escape, it must be followed by the quote or by itself inside
a quoted field. An invalid sequence or an incomplete escape is a malformed
quoted field. Doubling a quote is not an escape in this dialect. Outside a
quoted field the escape character is literal. Quoted fields may contain
delimiters and line breaks. A quoted null marker remains text, while an
unquoted matching marker represents SQL null.

The escape must be one character, cannot equal the delimiter and cannot be a
control character or surrogate half. It may equal the quote. A distinct escape
may occur in the unquoted null marker. Existing `CsvOptions` constructors
continue to select the quote as the escape.

For a caller-owned CSV reader, include the option in its SQL source call. The
source name remains `'input'`:

```sql
SELECT * FROM read_csv('input', header=true, quote='|', escape='!');
```

Rooted `QueryFilesSqlAsync` CSV sources accept the same `escape` option. For
example, `SELECT * FROM read_csv('daily/*.csv', quote='|', escape='!')` uses
the configured file-transfer root. `COPY` accepts `ESCAPE` on both export and
import. Use the same dialect to round trip:

```sql
COPY readings TO 'readings.csv' (FORMAT CSV, DELIMITER ';', QUOTE '|', ESCAPE '!');
COPY restored FROM 'readings.csv' (FORMAT CSV, DELIMITER ';', QUOTE '|', ESCAPE '!');
```

Malformed quoting remains an error even when CSV recovery skips conversion or
width errors. See [SQL COPY](sql-copy.md) and [SQL file queries](SqlFileQueries.md)
for root permissions, options and recovery behavior.
