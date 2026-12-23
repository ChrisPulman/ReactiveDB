// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB.Tests;

/// <summary>Records command text, parameters, transaction association and reader lifetime.</summary>
/// <param name="owner">Connection owning the command.</param>
internal sealed class RecordingCommand(RecordingConnection owner) : DbCommand
{
    /// <summary>Command parameters.</summary>
    private readonly RecordingParameterCollection _parameters = new();

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;

    public override int CommandTimeout { get; set; }

    public override CommandType CommandType { get; set; } = CommandType.Text;

    public override bool DesignTimeVisible { get; set; }

    public override UpdateRowSource UpdatedRowSource { get; set; }

    /// <summary>Gets whether the command was disposed.</summary>
    internal new bool Disposed { get; private set; }

    /// <summary>Gets or sets the exception thrown on the first disposal.</summary>
    internal Exception? DisposeFailure { get; set; }

    /// <summary>Gets the last reader.</summary>
    internal DbDataReader? Reader { get; private set; }

    /// <summary>Gets the number of preparation calls.</summary>
    internal int PrepareCount { get; private set; }

    /// <summary>Gets parameter values captured in ordinal order for each non-query execution attempt.</summary>
    internal List<object?[]> ExecutionParameters { get; } = [];

    protected override DbConnection? DbConnection { get; set; } = owner;

    protected override DbTransaction? DbTransaction { get; set; }

    protected override DbParameterCollection DbParameterCollection => _parameters;

    public override void Cancel() => owner.Events.Add("Cancel");

    public override void Prepare()
    {
        PrepareCount++;
        owner.Events.Add("Prepare");
    }

    public override int ExecuteNonQuery()
    {
        var values = new object?[_parameters.Count];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = _parameters[index].Value;
        }

        ExecutionParameters.Add(values);
        owner.Events.Add("ExecuteNonQuery");
        if (owner.ExecuteFailure is { } failure)
        {
            throw failure;
        }

        return owner.AffectedRows;
    }

    public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) =>
        owner.PendingCommand ?? base.ExecuteNonQueryAsync(cancellationToken);

    public override object? ExecuteScalar()
    {
        using var reader = ExecuteReader();
        return reader.Read() && reader.FieldCount > 0 ? reader.GetValue(0) : null;
    }

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        owner.Events.Add("ExecuteReader");
        if (owner.ExecuteFailure is { } failure)
        {
            throw failure;
        }

        Reader = owner.ReaderFactory?.Invoke(this) ?? owner.Results.CreateDataReader();
        return Reader;
    }

    protected override DbParameter CreateDbParameter() => new RecordingParameter();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !Disposed)
        {
            Disposed = true;
            owner.Events.Add("DisposeCommand");
            if (DisposeFailure is { } failure)
            {
                throw failure;
            }
        }

        base.Dispose(disposing);
    }
}
