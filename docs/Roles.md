# SQL roles and grants

ReactiveDB assigns the fixed `local_owner` principal to the existing database
APIs. A host can open a SQL-only session with the identity it has already
authenticated. Grant `CONNECT` to that identity or to one of its effective roles
before opening the session. The host controls authentication and access to the
database object and files.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var db = new Database();
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
var token = deadline.Token;

await db.ExecuteSqlAsync("CREATE TABLE inventory (id INTEGER PRIMARY KEY)", token);
await db.ExecuteSqlAsync("INSERT INTO inventory VALUES (1)", token);
await db.ExecuteSqlAsync("CREATE ROLE analyst", token);
await db.ExecuteSqlAsync("GRANT CONNECT ON DATABASE reactivedb TO analyst", token);
await db.ExecuteSqlAsync("GRANT USAGE ON SCHEMA main TO analyst", token);
await db.ExecuteSqlAsync("GRANT SELECT ON TABLE inventory TO analyst", token);

DatabaseSqlSession analyst = db.OpenSqlSession("analyst");
await foreach (var row in analyst.QuerySql("SELECT id FROM inventory", token))
{
    Console.WriteLine(row["id"]);
}

await db.ExecuteSqlAsync("REVOKE SELECT ON TABLE inventory FROM analyst RESTRICT", token);
```

`DatabaseFile.OpenSqlSession` offers the same API for files. A session accepts
`PREPARE`, `EXECUTE`, and `DEALLOCATE` and can watch results with
`WatchQueryAsync`. Restricted readers and watches stop with an access error at
the next delivery boundary when the policy changes. Reopen the stream to bind
again against the new policy.

Use `DatabaseSqlSession` for a host-authenticated identity whose SQL privileges
come from the live database role catalog. Use `RestrictedSqlSession` for a
read-only capability over a pinned snapshot. The host explicitly grants its
relations and can register and grant individual lazy input streams.

Roles can inherit one another with `GRANT role TO role`. Remove an edge with
`REVOKE role FROM role`. Cycles and attempts to drop roles with dependencies
fail. Object privileges use `GRANT privilege ON kind name TO role
[WITH GRANT OPTION]` and `REVOKE [GRANT OPTION FOR] privilege ON kind name FROM
role [RESTRICT | CASCADE]`. The default is `RESTRICT`. A `REVOKE` by the owner
removes the privilege whoever granted it. Any other session removes only the
grants it made. Put a schema, table, view or macro name that
is not a simple word in double quotes.

| Object kind | Privileges |
| --- | --- |
| `DATABASE` | `CONNECT` |
| `SCHEMA` | `USAGE` |
| `TABLE` | `SELECT`, `INSERT`, `UPDATE`, `DELETE` |
| `VIEW` | `SELECT`. The grant syntax also accepts write privileges, which have no effect on views. |
| `FUNCTION`, `MACRO` | `EXECUTE` |
| `DESTINATION` | `USE` |

An ordinary view requires its caller's access to the underlying sources.
The local owner can declare `CREATE VIEW name SQL SECURITY DEFINER AS ...`
after creating the first role. ReactiveDB binds its relation names against the
owner's search path at creation. A definer view can expose a fixed projection
without granting access to its source tables. Views are read-only.

Restricted sessions deny operations that need an ungranted privilege. This
includes reading tables or ordinary views without `SELECT`, writes without the
matching table privilege, calls without `EXECUTE`, and access to destinations
without `USE`. Updates that read target rows also require `SELECT`; returned
rows and conflict updates require their own privileges. Restricted COPY
requires a host file capability and a grant on each literal destination name.
Restricted sessions deny schema changes, `ATTACH` and `DETACH`, session
settings, `MERGE`, `EXPLAIN`, `DESCRIBE`, sequence operations, access to temporary
objects, extension functions, import and export, and maintenance commands.
They also deny writes to tables with foreign-key relationships and COPY paths
containing wildcards.
The owner manages roles and membership. A restricted principal can delegate
an object privilege if it has the grant option for that privilege.
The supported `information_schema` relations show objects according to the
session's privileges and omit stored macro bodies and view definitions. `SHOW TABLES` and
`SHOW ALL TABLES` also use this filtered catalog.

ReactiveDB does not implement row-level policies or per-row read predicates and
write checks. A table grant applies to the whole table. To limit what a role
can read, grant it `SELECT` on a read-only definer view with a fixed projection
or predicate, and do not grant access to the underlying tables.

Roles restrict SQL operations made through a restricted SQL session. They do
not protect data from a person who can read the database file or run code
inside the process. The host owns authentication, the database object,
and file access, and can use the owner APIs. Keep the file and process access
limited to trusted principals.

Authorization is recorded in checkpoint payload V10, journal payload V9 and
EXPORT manifest V4. A checkpoint with no roles uses its legacy format. A role
manifest imports into an empty database.
