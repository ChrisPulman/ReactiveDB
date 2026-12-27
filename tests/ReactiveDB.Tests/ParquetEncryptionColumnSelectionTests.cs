// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies host column-key selection fails without publishing credentials or bytes.</summary>
public sealed class ParquetEncryptionColumnSelectionTests
{
    /// <summary>Provider detail which must not be present in diagnostics.</summary>
    private const string ProviderDetail = "private-column-selector";

    /// <summary>Rejects provider failures without exposing their messages or emitting file bytes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SelectorFailureIsSanitizedBeforeWriting()
    {
        await using var output = new MemoryStream();
        var options = Options(static _ => throw new InvalidOperationException(ProviderDetail));
        var error = await Assert.That(async () => await Parquet.WriteAsync(Rows(), Schema(), output, options, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo("ParquetKeyRequired: a host-provided key is required.");
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(error.ToString().Contains(ProviderDetail, StringComparison.Ordinal)).IsFalse();
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Preserves host cancellation identity without exposing a selector's message.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SelectorCancellationIsSanitizedBeforeWriting()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await using var output = new MemoryStream();
        var options = Options(_ => throw new OperationCanceledException(ProviderDetail, cancellation.Token));
        var error = await Assert.That(async () => await Parquet.WriteAsync(Rows(), Schema(), output, options, CancellationToken.None)).Throws<OperationCanceledException>();
        await Assert.That(error!.CancellationToken).IsEqualTo(cancellation.Token);
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(error.ToString().Contains(ProviderDetail, StringComparison.Ordinal)).IsFalse();
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Rejects an unknown algorithm without publishing a file prefix.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsUnknownWriterAlgorithm()
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { Encryption = new() { KeyResolver = static _ => new byte[16], Algorithm = (ParquetEncryptionAlgorithm)int.MaxValue } };
        await Assert.That(async () => await Parquet.WriteAsync(Rows(), Schema(), output, options, CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Creates a host-controlled column selector with a valid footer credential.</summary>
    /// <param name="selector">The selector under test.</param>
    /// <returns>Writer options.</returns>
    private static ParquetWriteOptions Options(Func<IReadOnlyList<string>, ReadOnlyMemory<byte>?> selector) => new()
    {
        Encryption = new() { KeyResolver = static _ => new byte[16], ColumnKeyMetadata = selector },
    };

    /// <summary>Creates the one-column declared schema.</summary>
    /// <returns>The integer column.</returns>
    private static Dictionary<string, Type> Schema() => new() { ["id"] = typeof(int) };

    /// <summary>Provides a single integer row.</summary>
    /// <returns>The input row.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 1 };
    }
}
