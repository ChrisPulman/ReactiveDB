# Relational scalar commands

`RelationalDatabase` and `RelationalSession` expose `ExecuteScalarAsync(configure, parameters, cancellationToken)` and `ExecuteScalarBatchAsync<T>(configure, rows, bind, receive, cancellationToken)`. They use the selected provider's `DbCommand.ExecuteScalarAsync`, which returns a single scalar value rather than a stream of result rows. SQL syntax, parameter conventions, returned CLR types and cancellation behavior depend on the provider. See [Live databases](LiveDatabases.md) for connection factories and transaction scope.

A scalar result has three states:

| Provider result | `HasRow` | `IsNull` | `Value` |
| --- | --- | --- | --- |
| `null` | `false` | `false` | `null` |
| `DBNull.Value` | `true` | `true` | `null` |
| A value | `true` | `false` | The provider value |

These states reflect what the provider returns. A default `RelationalScalar` represents no row. `TryGet<T>(out T value)` returns `true` and the provider value when it is assignable to `T`. For no row, database null or an incompatible type, it returns `false` and sets the output to `default`. It does not convert between numeric or other CLR types. Inspect the flags when you need to distinguish missing from database null, and choose `T` according to the provider's actual return type.

## Executing a batch

A scalar batch configures and prepares one command, then consumes the asynchronous inputs in order. Before each execution, its parameter values are reset to database null and `bind` assigns the current input's values. The synchronous `receive(input, result)` callback runs once after each successful scalar execution, including when there is no row or the result is database null. The returned `long` counts input commands executed, not affected rows or non-null results.

The following example uses SQLite syntax and a provider that returns integer IDs as `long`. It assumes an `items` table with `id` and `label`, and a provider and SQLite version that support `RETURNING`. The returned list is published only after the database batch completes successfully.

    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Threading;
    using System.Threading.Tasks;
    using ReactiveDB;

    public static class ScalarExample
    {
        public static async Task<RelationalScalar> FindAsync(
            RelationalDatabase database, string label, CancellationToken token)
        {
            return await database.ExecuteScalarAsync(
                static command => command.CommandText =
                    "SELECT id FROM items WHERE label = @label LIMIT 1",
                new Dictionary<string, object?> { ["@label"] = label },
                token);
        }

        public static async Task<IReadOnlyList<(string Label, long Id)>> InsertAsync(
            RelationalDatabase database, IAsyncEnumerable<string> labels, CancellationToken token)
        {
            var results = new List<(string Label, long Id)>();
            await database.ExecuteScalarBatchAsync(
                static command =>
                {
                    command.CommandText = "INSERT INTO items(label) VALUES (@label) RETURNING id";
                    var parameter = command.CreateParameter();
                    parameter.ParameterName = "@label";
                    parameter.DbType = DbType.String;
                    parameter.Value = DBNull.Value;
                    command.Parameters.Add(parameter);
                },
                labels,
                static (parameters, label) => parameters["@label"].Value = label,
                (label, result) =>
                {
                    if (result.TryGet<long>(out var id))
                    {
                        results.Add((label, id));
                    }
                },
                token);
            return results;
        }
    }

Pass values through parameters, as shown. Do not interpolate untrusted values into SQL text. Parameters do not quote identifiers, so keep identifiers trusted or use a provider-specific identifier-quoting mechanism. The application supplies and deploys its own compatible ADO.NET provider.

## Transactions and lifetime

The database scalar operation uses an operation-owned connection, as with `ExecuteAsync`. The database batch runs inside its own transaction and returns successfully only after commit. A session operation participates in its existing transaction and its results remain provisional until that transaction commits. Use the session sequentially, await each operation before leaving its scope, and do not reenter it or overlap another operation. Savepoints follow the session's existing scope and provider rules.

Input enumeration, binding and receiving run within the batch transaction. Callback results are provisional: a later execution, callback, cancellation or commit can fail. Keep callback side effects local until commit succeeds, and discard collected results on failure. Bound any application-owned collection according to the workload. The callback is synchronous and should not launch unobserved asynchronous work.

Required arguments are validated before a connection is created. Cancellation is checked around provider execution and after callbacks, but actual interruption and rollback depend on the provider. A failure or cancellation of the database batch attempts rollback. A canceled remote write can require reconciliation before retrying. Provider exceptions, callback exceptions and transaction or cleanup failures can propagate to the caller.
