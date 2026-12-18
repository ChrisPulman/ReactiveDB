# Typed SQL parameters

`SqlParameters.Prepare(sql)` creates an immutable reusable template. Use `Bind(value1, value2)` for `?` or `$1` positional placeholders, or `BindNamed(dictionary)` for `$name` placeholders (dictionary keys omit `$`). Positional indexes start at one and must be contiguous. Parameter styles cannot be mixed. Names are case sensitive. Missing and excess values are errors.

Call `.Query(database.Current)` or `.Query(transaction)` to enumerate results, or `.ExecuteAsync(database)` / `.ExecuteAsync(transaction)` for writes. Cancellation tokens are accepted by both operations. Values remain typed CLR scalars; values never become SQL source text. Bindings copy argument collections and support concurrent reuse and deferred enumeration.

```csharp
using ReactiveDB;

var database = new Database();
await database.ExecuteSqlAsync("CREATE TABLE people (id INTEGER, name VARCHAR)", CancellationToken.None);
var insert = SqlParameters.Prepare("INSERT INTO people VALUES ($1, $2)");
await insert.Bind(1, "O'Brien").ExecuteAsync(database);
var query = SqlParameters.Prepare("SELECT name FROM people WHERE id = ?");
var rows = await query.Bind(1).Query(database.Current).ToArrayAsync();
```

Bindings apply to scalar expression and VALUES positions. SQL positions requiring identifiers or literal counts (such as LIMIT/OFFSET and literal-only table function arguments) retain their existing grammar restrictions.

Templates accept a single SELECT, VALUES, INSERT, UPDATE or DELETE statement without a semicolon. Schema definitions and persisted views/defaults are deliberately excluded. Only immutable scalar CLR values are accepted; mutable objects and collections are rejected. Quotes, doubled quote escapes, line comments and nested block comments are lexed before placeholders are recognized. Comments are removed. Dollar quoted strings are rejected. Preparation validates template syntax and bindings; execution performs normal SQL parsing and type conversion. Query plans are rebound on execution so current transaction schema is honored.
