// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar result states and exact provider-value access.</summary>
public sealed class RelationalScalarValueTests
{
    /// <summary>Provider result column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Sample integer returned by the provider.</summary>
    private const int SampleNumber = 42;

    /// <summary>Sample text returned by the provider.</summary>
    private const string SampleText = "scalar value";

    /// <summary>The default result represents no row and returns the default value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultHasNoRow()
    {
        RelationalScalar result = default;
        await Assert.That(result.HasRow).IsFalse();
        await Assert.That(result.IsNull).IsFalse();
        await Assert.That(result.Value).IsNull();
        await Assert.That(result.TryGet(out int value)).IsFalse();
        await Assert.That(value).IsEqualTo(0);
    }

    /// <summary>An empty provider result is distinct from a database null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyResultHasNoRow()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add(ValueColumn, typeof(int));
        var result = await ExecuteAsync(connection);
        await Assert.That(result.HasRow).IsFalse();
        await Assert.That(result.IsNull).IsFalse();
        await Assert.That(result.Value).IsNull();
        await Assert.That(result.TryGet(out int value)).IsFalse();
        await Assert.That(value).IsEqualTo(0);
    }

    /// <summary>A provider database null has a row but no readable value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseNullHasRow()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add(ValueColumn, typeof(int));
        _ = connection.Results.Rows.Add(DBNull.Value);
        var result = await ExecuteAsync(connection);
        await Assert.That(result.HasRow).IsTrue();
        await Assert.That(result.IsNull).IsTrue();
        await Assert.That(result.Value).IsNull();
        await Assert.That(result.TryGet(out int value)).IsFalse();
        await Assert.That(value).IsEqualTo(0);
        await Assert.That(result.TryGet(out string? text)).IsFalse();
        await Assert.That(text).IsNull();
    }

    /// <summary>Exact provider values are returned without numeric conversion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericValueRequiresAssignableType()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add(ValueColumn, typeof(int));
        _ = connection.Results.Rows.Add(SampleNumber);
        var result = await ExecuteAsync(connection);
        await Assert.That(result.HasRow).IsTrue();
        await Assert.That(result.IsNull).IsFalse();
        await Assert.That(result.Value).IsEqualTo(SampleNumber);
        await Assert.That(result.TryGet(out int value)).IsTrue();
        await Assert.That(value).IsEqualTo(SampleNumber);
        await Assert.That(result.TryGet(out object? boxed)).IsTrue();
        await Assert.That(boxed).IsEqualTo(SampleNumber);
        await Assert.That(result.TryGet(out long wrongNumber)).IsFalse();
        await Assert.That(wrongNumber).IsEqualTo(0L);
        await Assert.That(result.TryGet(out string? wrongText)).IsFalse();
        await Assert.That(wrongText).IsNull();
    }

    /// <summary>A provider value can be read through an assignable interface.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReferenceValueSupportsAssignableTypes()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add(ValueColumn, typeof(string));
        _ = connection.Results.Rows.Add(SampleText);
        var result = await ExecuteAsync(connection);
        await Assert.That(result.HasRow).IsTrue();
        await Assert.That(result.IsNull).IsFalse();
        await Assert.That(result.Value).IsEqualTo(SampleText);
        await Assert.That(result.TryGet(out string? value)).IsTrue();
        await Assert.That(value).IsEqualTo(SampleText);
        await Assert.That(result.TryGet(out IComparable? comparable)).IsTrue();
        await Assert.That(comparable).IsSameReferenceAs(result.Value);
        await Assert.That(result.TryGet(out int wrongNumber)).IsFalse();
        await Assert.That(wrongNumber).IsEqualTo(0);
    }

    /// <summary>Executes a scalar through the database facade and recording provider.</summary>
    /// <param name="connection">Prepared recording connection.</param>
    /// <returns>The scalar result.</returns>
    private static Task<RelationalScalar> ExecuteAsync(RecordingConnection connection)
    {
        var database = new RelationalDatabase(() => connection);
        return database.ExecuteScalarAsync(static command => command.CommandText = "SELECT value", null, CancellationToken.None);
    }
}
