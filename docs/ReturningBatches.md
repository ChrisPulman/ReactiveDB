# Prepared batches with returned rows

`RelationalDatabase.ExecuteReturningBatchAsync<T>` and `RelationalSession.ExecuteReturningBatchAsync<T>` prepare one command and execute it once per item in an `IAsyncEnumerable<T>`. They take `configure`, `rows`, `bind`, `receive` and `cancellationToken` arguments, in that order. The result is a `Task<long>` containing the number of input commands executed, including commands that returned no rows. It is not the number of returned rows or affected rows.

`configure` sets the SQL and reusable parameters once. Before each input, parameter values are reset to database null, then `bind` assigns the current values. For every row in that execution's first result set, the synchronous `receive(input, record)` callback runs before the reader advances. A command may return zero, one or many rows. An additional result set raises `InvalidOperationException`. Copy the required values in the callback. Do not retain the `IDataRecord` or reader.

The database overload opens its own transaction and completes only after a successful commit. The session overload participates in the existing transaction. Its work commits only with the outer transaction. Use the session sequentially and complete the batch before its transaction callback returns. A failure or cancellation of the database operation attempts rollback. Provider behavior determines actual cancellation and rollback outcomes.

## SQLite example

The following method assumes a SQLite table `items` with an integer primary key `id` and a text `label`, and a provider and SQLite version supporting `RETURNING`. It binds each label and copies the returned ID into a local list. The list is returned only after the database overload completes and commits.

    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Threading;
    using System.Threading.Tasks;
    using ReactiveDB;

    public static class ReturningBatchExample
    {
        public static async Task<IReadOnlyList<(string Label, long Id)>> InsertAsync(
            RelationalDatabase database, IAsyncEnumerable<string> labels, CancellationToken token)
        {
            var returned = new List<(string Label, long Id)>();
            await database.ExecuteReturningBatchAsync(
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
                (label, record) => returned.Add((label, record.GetInt64(0))),
                token);
            return returned;
        }
    }

The input sequence, `bind` and `receive` all execute inside the transaction. Callback results are provisional until commit. A later input error, callback exception, cancellation, extra result set or commit failure can prevent success. Do not publish callback side effects as committed results. If collecting values in memory, discard them on failure and choose an application-appropriate bound on the input and returned rows. The API does not impose a result collection limit or automatically buffer callback results.

SQL syntax, prepared-command behavior, returned CLR types and support for returning rows vary by provider and server version. The callback must handle provider-specific types and database nulls. Use a synchronous callback. An async lambda assigned to this action returns before its work completes and may access a disposed reader. Reentering an active session operation is unsupported. See [Live databases](LiveDatabases.md) for connection ownership, transactions and ordinary prepared batches.
