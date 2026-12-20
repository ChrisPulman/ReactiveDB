// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB.Tests;

/// <summary>Provider double recording commands and ownership transitions without an external provider.</summary>
internal sealed class RecordingConnection : DbConnection
{
    /// <summary>Current connection state.</summary>
    private ConnectionState _state;

    [AllowNull]
    public override string ConnectionString { get; set; } = string.Empty;

    public override string Database => "recording";

    public override string DataSource => "recording";

    public override string ServerVersion => "1";

    public override ConnectionState State => _state;

    /// <summary>Gets or sets the reader data.</summary>
    internal DataTable Results { get; set; } = new();

    /// <summary>Gets or sets the affected row count.</summary>
    internal int AffectedRows { get; set; } = 1;

    /// <summary>Gets created commands.</summary>
    internal List<RecordingCommand> Commands { get; } = [];

    /// <summary>Gets recorded lifecycle events.</summary>
    internal new List<string> Events { get; } = [];

    /// <summary>Gets the last transaction.</summary>
    internal RecordingTransaction? LastTransaction { get; private set; }

    /// <summary>Gets whether this connection was disposed.</summary>
    internal new bool Disposed { get; private set; }

    /// <summary>Gets or sets an opening failure.</summary>
    internal Exception? OpenFailure { get; set; }

    /// <summary>Gets or sets an execution failure.</summary>
    internal Exception? ExecuteFailure { get; set; }

    /// <summary>Gets or sets a commit failure.</summary>
    internal Exception? CommitFailure { get; set; }

    /// <summary>Gets or sets a rollback failure.</summary>
    internal Exception? RollbackFailure { get; set; }

    /// <summary>Gets or sets a custom reader factory.</summary>
    internal Func<RecordingCommand, DbDataReader>? ReaderFactory { get; set; }

    /// <summary>Gets or sets a pending command result for concurrency tests.</summary>
    internal Task<int>? PendingCommand { get; set; }

    public override void ChangeDatabase(string databaseName) => Events.Add("ChangeDatabase");

    public override void Close()
    {
        _state = ConnectionState.Closed;
        Events.Add("Close");
    }

    public override void Open()
    {
        Events.Add("Open");
        if (OpenFailure is { } failure)
        {
            throw failure;
        }

        _state = ConnectionState.Open;
    }

    public override Task OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Open();
        return Task.CompletedTask;
    }

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
    {
        Events.Add("BeginTransaction");
        LastTransaction = new(this, isolationLevel);
        return LastTransaction;
    }

    protected override DbCommand CreateDbCommand()
    {
        var command = new RecordingCommand(this);
        Commands.Add(command);
        Events.Add("CreateCommand");
        return command;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !Disposed)
        {
            Disposed = true;
            Events.Add("DisposeConnection");
            _state = ConnectionState.Closed;
            Results.Dispose();
        }

        base.Dispose(disposing);
    }
}
