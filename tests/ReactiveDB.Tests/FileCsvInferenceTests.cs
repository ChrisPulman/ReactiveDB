// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks direct CSV schema discovery, cancellation and ownership.</summary>
public sealed class FileCsvInferenceTests
{
    /// <summary>First positive integer lost by binary64 rounding.</summary>
    private const string UnsafeInteger = "9007199254740993";

    /// <summary>Literal input path for option parsing.</summary>
    private const string Input = "'input.csv'";

    /// <summary>Empty sources retain explicit schema and do not close the caller's stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyExplicitSchema()
    {
        await using var input = new MemoryStream();
        var options = SqlFileOptions.Parse("'input.csv', columns={'id':'INTEGER'}");
        var data = await SqlFileCsv.ReadAsync(input, options, CancellationToken.None);
        await Assert.That(data.Names[0]).IsEqualTo("id");
        await Assert.That(data.Types[0]).IsEqualTo("INTEGER");
        await Assert.That(await data.Rows.CountAsync()).IsEqualTo(0);
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Rejects constraints hidden in a directly supplied column type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDeclaredType()
    {
        await using var input = new MemoryStream();
        var options = SqlFileOptions.Parse(Input) with { Columns = new() { ["id"] = "INTEGER NOT NULL" } };
        await Assert.That(async () => await SqlFileCsv.ReadAsync(input, options, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Disposes parsing after a failure or cancellation without closing the stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoveryFailureAndCancellation()
    {
        await using var malformed = Stream("name\n\"unterminated");
        var options = SqlFileOptions.Parse(Input);
        await Assert.That(async () => await SqlFileCsv.ReadAsync(malformed, options, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(malformed.CanRead).IsTrue();

        await using var cancelledInput = Stream("id\n1\n");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await SqlFileCsv.ReadAsync(cancelledInput, options, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(cancelledInput.CanRead).IsTrue();
    }

    /// <summary>Early disposal and enumeration cancellation leave the source stream open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalAndCancellation()
    {
        await using var input = Stream("id\n1\n2\n");
        var options = SqlFileOptions.Parse(Input);
        var data = await SqlFileCsv.ReadAsync(input, options, CancellationToken.None);
        await using (var cursor = data.Rows.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[0]).IsEqualTo(1L);
        }

        await Assert.That(input.CanRead).IsTrue();
        await using var another = Stream("id\n1\n2\n");
        var pending = await SqlFileCsv.ReadAsync(another, options, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = pending.Rows.GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(another.CanRead).IsTrue();
    }

    /// <summary>Keeps overflowing, nonfinite and mixed precision-sensitive values as text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericInferencePreservesValues()
    {
        const string textType = "VARCHAR";
        const string text = "overflow,nonfinite,mixed,reverse,safe\n9223372036854775808,1e999,9007199254740993,1.5,9007199254740992\n1,NaN,1.5,9007199254740993,1.5\n";
        await using var input = Stream(text);
        var data = await SqlFileCsv.ReadAsync(input, SqlFileOptions.Parse(Input), CancellationToken.None);
        var rows = await data.Rows.ToArrayAsync();
        await Assert.That(data.Types[0]).IsEqualTo(textType);
        await Assert.That(data.Types[1]).IsEqualTo(textType);
        await Assert.That(data.Types[2]).IsEqualTo(textType);
        await Assert.That(data.Types[3]).IsEqualTo(textType);
        await Assert.That(data.Types[4]).IsEqualTo("DOUBLE");
        await Assert.That(rows[0][0]).IsEqualTo("9223372036854775808");
        await Assert.That(rows[0][1]).IsEqualTo("1e999");
        await Assert.That(rows[0][2]).IsEqualTo(UnsafeInteger);
        await Assert.That(rows[1][3]).IsEqualTo(UnsafeInteger);
        const double exactLimit = 9007199254740992D;
        await Assert.That(rows[0][4]).IsEqualTo(exactLimit);
    }

    /// <summary>Rejects a later integer or nonfinite value that cannot fit a sampled double schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LaterDoubleValuesMustRemainRepresentable()
    {
        foreach (var late in new[] { UnsafeInteger, "9223372036854775808", "1e999", "NaN" })
        {
            var text = new StringBuilder("value\n");
            const int sampleRows = 256;
            for (var index = 0; index < sampleRows; index++)
            {
                _ = text.Append("1.5\n");
            }

            _ = text.Append(late);
            await using var input = Stream(text.ToString());
            var data = await SqlFileCsv.ReadAsync(input, SqlFileOptions.Parse(Input), CancellationToken.None);
            await Assert.That(async () => await data.Rows.ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Creates an in-memory UTF-8 source.</summary>
    /// <param name="text">CSV text.</param>
    /// <returns>Readable source.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Stream(string text) => new(Encoding.UTF8.GetBytes(text));
}
