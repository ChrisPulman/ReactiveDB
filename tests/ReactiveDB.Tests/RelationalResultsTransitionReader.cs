// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Delays result transitions independently of the supplied cancellation signal.</summary>
internal sealed class RelationalResultsTransitionReader : DbDataReader
{
    /// <summary>Physical two-result source.</summary>
    private readonly DataTableReader _reader;

    /// <summary>Initializes a new instance of the <see cref="RelationalResultsTransitionReader"/> class.</summary>
    internal RelationalResultsTransitionReader()
    {
        var first = new DataTable();
        _ = first.Columns.Add("Id", typeof(int));
        _ = first.Rows.Add(1);
        var second = first.Copy();
        _reader = new([first, second]);
    }

    /// <inheritdoc/>
    public override int FieldCount => _reader.FieldCount;

    /// <inheritdoc/>
    public override bool HasRows => _reader.HasRows;

    /// <inheritdoc/>
    public override bool IsClosed => _reader.IsClosed;

    /// <inheritdoc/>
    public override int RecordsAffected => _reader.RecordsAffected;

    /// <inheritdoc/>
    public override int Depth => _reader.Depth;

    /// <summary>Gets notification that the provider transition has started.</summary>
    internal TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets the provider transition completion controlled by the test.</summary>
    internal TaskCompletionSource<bool> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets whether disposal occurred.</summary>
    internal bool Disposed { get; private set; }

    /// <inheritdoc/>
    public override object this[int ordinal] => _reader[ordinal];

    /// <inheritdoc/>
    public override object this[string name] => _reader[name];

    /// <inheritdoc/>
    public override async Task<bool> NextResultAsync(CancellationToken cancellationToken)
    {
        _ = Entered.TrySetResult(true);
        var advance = await Completion.Task.ConfigureAwait(false);
        return advance && _reader.NextResult();
    }

    /// <inheritdoc/>
    public override bool NextResult() => _reader.NextResult();

    /// <inheritdoc/>
    public override void Close() => _reader.Close();

    /// <inheritdoc/>
    public override bool Read() => _reader.Read();

    /// <inheritdoc/>
    public override Task<bool> ReadAsync(CancellationToken cancellationToken) => _reader.ReadAsync(cancellationToken);

    /// <inheritdoc/>
    public override string GetName(int ordinal) => _reader.GetName(ordinal);

    /// <inheritdoc/>
    public override string GetDataTypeName(int ordinal) => _reader.GetDataTypeName(ordinal);

    /// <inheritdoc/>
    public override Type GetFieldType(int ordinal) => _reader.GetFieldType(ordinal);

    /// <inheritdoc/>
    public override object GetValue(int ordinal) => _reader.GetValue(ordinal);

    /// <inheritdoc/>
    public override int GetValues(object[] values) => _reader.GetValues(values);

    /// <inheritdoc/>
    public override int GetOrdinal(string name) => _reader.GetOrdinal(name);

    /// <inheritdoc/>
    public override bool GetBoolean(int ordinal) => _reader.GetBoolean(ordinal);

    /// <inheritdoc/>
    public override byte GetByte(int ordinal) => _reader.GetByte(ordinal);

    /// <inheritdoc/>
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => _reader.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);

    /// <inheritdoc/>
    public override char GetChar(int ordinal) => _reader.GetChar(ordinal);

    /// <inheritdoc/>
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => _reader.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);

    /// <inheritdoc/>
    public override Guid GetGuid(int ordinal) => _reader.GetGuid(ordinal);

    /// <inheritdoc/>
    public override short GetInt16(int ordinal) => _reader.GetInt16(ordinal);

    /// <inheritdoc/>
    public override int GetInt32(int ordinal) => _reader.GetInt32(ordinal);

    /// <inheritdoc/>
    public override long GetInt64(int ordinal) => _reader.GetInt64(ordinal);

    /// <inheritdoc/>
    public override float GetFloat(int ordinal) => _reader.GetFloat(ordinal);

    /// <inheritdoc/>
    public override double GetDouble(int ordinal) => _reader.GetDouble(ordinal);

    /// <inheritdoc/>
    public override string GetString(int ordinal) => _reader.GetString(ordinal);

    /// <inheritdoc/>
    public override decimal GetDecimal(int ordinal) => _reader.GetDecimal(ordinal);

    /// <inheritdoc/>
    public override DateTime GetDateTime(int ordinal) => _reader.GetDateTime(ordinal);

    /// <inheritdoc/>
    public override bool IsDBNull(int ordinal) => _reader.IsDBNull(ordinal);

    /// <inheritdoc/>
    public override IEnumerator GetEnumerator() => ((IEnumerable)_reader).GetEnumerator();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Disposed = true;
            _reader.Dispose();
        }

        base.Dispose(disposing);
    }
}
