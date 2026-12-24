// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if !CORE_ONLY
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using ReactiveDB;
#endif

namespace Smoke;

#if !CORE_ONLY
/// <summary>Checks typed live projections with a provider-free connection.</summary>
internal static class SqliteLiveProjectionChecks
{
    /// <summary>Non-null status returned by the provider fixture.</summary>
    private const string ReadyStatus = "ready";

    /// <summary>First source key.</summary>
    private const long FirstId = 7L;

    /// <summary>Second source key.</summary>
    private const long SecondId = 9L;

    /// <summary>Streams and checks projected rows and quoted identifiers.</summary>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">Projection did not match the fixture.</exception>
    internal static async Task VerifyAsync()
    {
        const int ExpectedCount = 2;
        var connection = new ProjectionConnection();
        var database = SqliteLive.Connect(() => connection);
        var rows = await SqliteLive.ReadTableAsync(
            database,
            "items\"archive",
            "main",
            static record => new Reading(record.GetInt64(0), record.IsDBNull(1) ? null : record.GetString(1)),
            CancellationToken.None)
            .ToArrayAsync().ConfigureAwait(false);
        if (connection.LastCommand != "SELECT * FROM \"main\".\"items\"\"archive\""
            || rows.Length != ExpectedCount
            || rows[0] != new Reading(FirstId, ReadyStatus)
            || rows[1] != new Reading(SecondId, null))
        {
            throw new InvalidOperationException("Unexpected live SQLite projection.");
        }
    }

    /// <summary>A typed projection produced while the provider reader is active.</summary>
    /// <param name="Id">Reading identifier.</param>
    /// <param name="Status">Optional reading status.</param>
    private readonly record struct Reading(long Id, string? Status);

    /// <summary>A minimal connection that supplies deterministic in-memory rows.</summary>
    internal sealed class ProjectionConnection : DbConnection
    {
        /// <summary>Current connection state.</summary>
        private ConnectionState _state;

        /// <inheritdoc />
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;

        /// <inheritdoc />
        public override string Database => "smoke";

        /// <inheritdoc />
        public override string DataSource => "smoke";

        /// <inheritdoc />
        public override string ServerVersion => "1";

        /// <inheritdoc />
        public override ConnectionState State => _state;

        /// <summary>Gets a value indicating whether the fixture supplies only the non-null status projection.</summary>
        internal bool StatusOnly { get; init; }

        /// <summary>Gets the optional result reader factory for multi-result checks.</summary>
        internal Func<CommandBehavior, DbDataReader>? ReaderFactory { get; init; }

        /// <summary>Gets or sets the executed command text.</summary>
        internal string? LastCommand { get; set; }

        /// <inheritdoc />
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Close() => _state = ConnectionState.Closed;

        /// <inheritdoc />
        public override void Open() => _state = ConnectionState.Open;

        /// <inheritdoc />
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();

        /// <inheritdoc />
        protected override DbCommand CreateDbCommand() => new ProjectionCommand(this);
    }

    /// <summary>Returns fixed records for the live table query.</summary>
    /// <param name="owner">Connection that records the query.</param>
    private sealed class ProjectionCommand(ProjectionConnection owner) : DbCommand
    {
        /// <inheritdoc />
        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;

        /// <inheritdoc />
        public override int CommandTimeout { get; set; }

        /// <inheritdoc />
        public override CommandType CommandType { get; set; }

        /// <inheritdoc />
        public override bool DesignTimeVisible { get; set; }

        /// <inheritdoc />
        public override UpdateRowSource UpdatedRowSource { get; set; }

        /// <inheritdoc />
        protected override DbConnection? DbConnection { get; set; } = owner;

        /// <inheritdoc />
        protected override DbTransaction? DbTransaction { get; set; }

        /// <inheritdoc />
        protected override DbParameterCollection DbParameterCollection => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Cancel() { }

        /// <inheritdoc />
        public override void Prepare() { }

        /// <inheritdoc />
        public override int ExecuteNonQuery() => throw new NotSupportedException();

        /// <inheritdoc />
        public override object? ExecuteScalar()
        {
            using var reader = ExecuteReader();
            return reader.Read() && reader.FieldCount > 0 ? reader.GetValue(0) : null;
        }

        /// <inheritdoc />
        protected override DbParameter CreateDbParameter() => throw new NotSupportedException();

        /// <inheritdoc />
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            owner.LastCommand = CommandText;
            if (owner.ReaderFactory is { } factory)
            {
                return factory(behavior);
            }

            var table = new DataTable();
            if (owner.StatusOnly)
            {
                _ = table.Columns.Add("status", typeof(string));
                _ = table.Rows.Add(ReadyStatus);
                return table.CreateDataReader();
            }

            _ = table.Columns.Add("id", typeof(long));
            _ = table.Columns.Add("status", typeof(string));
            _ = table.Rows.Add(FirstId, ReadyStatus);
            _ = table.Rows.Add(SecondId, DBNull.Value);
            return table.CreateDataReader();
        }
    }
}
#endif
