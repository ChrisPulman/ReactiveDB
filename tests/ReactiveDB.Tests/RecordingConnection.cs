// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB.Tests;

/// <summary>Provider double recording commands and ownership transitions without an external provider.</summary>
internal sealed class RecordingConnection : DbConnection
{
    private ConnectionState _state;
    [AllowNull]
    public override string ConnectionString { get; set; } = string.Empty;
    public override string Database => "recording";
    public override string DataSource => "recording";
    public override string ServerVersion => "1";
    public override ConnectionState State => _state;
    internal DataTable Results { get; set; } = new();
    internal int AffectedRows { get; set; } = 1;
    internal List<RecordingCommand> Commands { get; } = [];
    internal List<string> Events { get; } = [];
    internal RecordingTransaction? LastTransaction { get; private set; }
    internal bool Disposed { get; private set; }
    internal Exception? OpenFailure { get; set; }
    internal Exception? ExecuteFailure { get; set; }
    internal Exception? CommitFailure { get; set; }
    internal Exception? RollbackFailure { get; set; }
    internal Func<RecordingCommand, DbDataReader>? ReaderFactory { get; set; }
    public override void ChangeDatabase(string databaseName) => Events.Add("ChangeDatabase");
    public override void Close() { _state = ConnectionState.Closed; Events.Add("Close"); }
    public override void Open()
    {
        Events.Add("Open");
        if (OpenFailure is { } failure) { throw failure; }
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
        LastTransaction = new RecordingTransaction(this, isolationLevel);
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
        if (disposing && !Disposed) { Disposed = true; Events.Add("DisposeConnection"); _state = ConnectionState.Closed; Results.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>Records command text, parameters, transaction association and reader lifetime.</summary>
internal sealed class RecordingCommand(RecordingConnection owner) : DbCommand
{
    private readonly RecordingParameterCollection _parameters = new();
    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;
    public override int CommandTimeout { get; set; }
    public override CommandType CommandType { get; set; } = CommandType.Text;
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    protected override DbConnection? DbConnection { get; set; } = owner;
    protected override DbTransaction? DbTransaction { get; set; }
    protected override DbParameterCollection DbParameterCollection => _parameters;
    internal bool Disposed { get; private set; }
    internal DbDataReader? Reader { get; private set; }
    public override void Cancel() => owner.Events.Add("Cancel");
    public override void Prepare() => owner.Events.Add("Prepare");
    public override int ExecuteNonQuery()
    {
        owner.Events.Add("ExecuteNonQuery");
        if (owner.ExecuteFailure is { } failure) { throw failure; }
        return owner.AffectedRows;
    }
    public override object? ExecuteScalar()
    {
        using var reader = ExecuteReader();
        return reader.Read() && reader.FieldCount > 0 ? reader.GetValue(0) : null;
    }
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        owner.Events.Add("ExecuteReader");
        if (owner.ExecuteFailure is { } failure) { throw failure; }
        Reader = owner.ReaderFactory?.Invoke(this) ?? owner.Results.CreateDataReader();
        return Reader;
    }
    protected override DbParameter CreateDbParameter() => new RecordingParameter();
    protected override void Dispose(bool disposing)
    {
        if (disposing && !Disposed) { Disposed = true; owner.Events.Add("DisposeCommand"); }
        base.Dispose(disposing);
    }
}

/// <summary>Records transaction completion, cancellation and disposal.</summary>
internal sealed class RecordingTransaction(RecordingConnection owner, IsolationLevel isolation) : DbTransaction
{
    public override IsolationLevel IsolationLevel => isolation;
    protected override DbConnection DbConnection => owner;
    internal bool Committed { get; private set; }
    internal bool RolledBack { get; private set; }
    internal bool Disposed { get; private set; }
    internal CancellationToken RollbackToken { get; private set; }
    public override void Commit()
    {
        owner.Events.Add("Commit");
        if (owner.CommitFailure is { } failure) { throw failure; }
        Committed = true;
    }
    public override void Rollback()
    {
        owner.Events.Add("Rollback");
        if (owner.RollbackFailure is { } failure) { throw failure; }
        RolledBack = true;
    }
    public override Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        RollbackToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        Rollback();
        return Task.CompletedTask;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !Disposed) { Disposed = true; owner.Events.Add("DisposeTransaction"); }
        base.Dispose(disposing);
    }
}

/// <summary>Mutable typed provider parameter.</summary>
internal sealed class RecordingParameter : DbParameter
{
    public override DbType DbType { get; set; }
    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
    public override bool IsNullable { get; set; }
    [AllowNull]
    public override string ParameterName { get; set; } = string.Empty;
    [AllowNull]
    public override string SourceColumn { get; set; } = string.Empty;
    public override object? Value { get; set; }
    public override bool SourceColumnNullMapping { get; set; }
    public override int Size { get; set; }
    public override void ResetDbType() => DbType = DbType.Object;
}

/// <summary>Ordered provider parameter collection with name lookup.</summary>
internal sealed class RecordingParameterCollection : DbParameterCollection
{
    private readonly List<DbParameter> _items = [];
    public override int Count => _items.Count;
    public override object SyncRoot => ((ICollection)_items).SyncRoot;
    public override int Add(object value) { _items.Add((DbParameter)value); return _items.Count - 1; }
    public override void AddRange(Array values) { foreach (var value in values) { Add(value!); } }
    public override void Clear() => _items.Clear();
    public override bool Contains(object value) => _items.Contains((DbParameter)value);
    public override bool Contains(string value) => IndexOf(value) >= 0;
    public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    public override IEnumerator GetEnumerator() => _items.GetEnumerator();
    public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);
    public override int IndexOf(string parameterName) => _items.FindIndex(item => item.ParameterName == parameterName);
    public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);
    public override void Remove(object value) => _items.Remove((DbParameter)value);
    public override void RemoveAt(int index) => _items.RemoveAt(index);
    public override void RemoveAt(string parameterName) => RemoveAt(IndexOf(parameterName));
    protected override DbParameter GetParameter(int index) => _items[index];
    protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];
    protected override void SetParameter(int index, DbParameter value) => _items[index] = value;
    protected override void SetParameter(string parameterName, DbParameter value)
    {
        var index = IndexOf(parameterName);
        if (index < 0) { _items.Add(value); } else { _items[index] = value; }
    }
}
