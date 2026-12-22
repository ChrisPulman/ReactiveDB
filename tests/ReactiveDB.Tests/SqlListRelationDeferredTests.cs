// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests source ordinality after deferred schema discovery.</summary>
public sealed class SqlListRelationDeferredTests
{
    /// <summary>The discovered source column.</summary>
    private const string ValueColumn = "value";

    /// <summary>The appended source position column.</summary>
    private const string PositionColumn = "ordinality";

    /// <summary>Expected discovered field count after appending ordinality.</summary>
    private const int OutputFieldCount = 2;

    /// <summary>The first source position.</summary>
    private const long FirstPosition = 1;

    /// <summary>The second source position.</summary>
    private const long SecondPosition = 2;

    /// <summary>Preserves a genuinely deferred schema and numbers each resolved source row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Append_DeferredSource_ResolvesBeforeAddingOrdinality()
    {
        var resolved = false;
        var source = new SqlDeferred(
            _ =>
            {
                resolved = true;
                return ValueTask.FromResult(new SqlResult([ValueColumn], Rows()));
            },
            CancellationToken.None).Result;
        var result = SqlSourceOrdinality.Append(source, CancellationToken.None);
        await Assert.That(resolved).IsFalse();
        var pending = result.Rows as SqlDeferred;
        await Assert.That(pending).IsNotNull();
        var bound = await pending!.ResolveAsync(CancellationToken.None);
        await Assert.That(resolved).IsTrue();
        await Assert.That(bound.Names.Length).IsEqualTo(OutputFieldCount);
        await Assert.That(bound.Names[0]).IsEqualTo(ValueColumn);
        await Assert.That(bound.Names[^1]).IsEqualTo(PositionColumn);
        var position = FirstPosition;
        await foreach (var row in bound.Rows)
        {
            await Assert.That(row[ValueColumn]).IsEqualTo(position);
            await Assert.That(row[PositionColumn]).IsEqualTo(position);
            position++;
        }

        await Assert.That(position).IsEqualTo(SecondPosition + FirstPosition);
    }

    /// <summary>Rejects an ordinality collision discovered only when the deferred source resolves.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Append_DeferredCollision_ThrowsAfterResolution()
    {
        var source = new SqlDeferred(
            static _ => ValueTask.FromResult(new SqlResult([PositionColumn], Rows())),
            CancellationToken.None).Result;
        var result = SqlSourceOrdinality.Append(source, CancellationToken.None);
        await Assert.That(async () => await ((SqlDeferred)result.Rows).ResolveAsync(CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Produces independent rows for each resolved execution.</summary>
    /// <returns>Source values matching their expected positions.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [ValueColumn] = FirstPosition };
        yield return new Dictionary<string, object?> { [ValueColumn] = SecondPosition };
    }
}
