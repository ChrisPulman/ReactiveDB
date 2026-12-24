// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table row width failures and producer cleanup during export.</summary>
public sealed class ExcelTableExportWidthTests
{
    /// <summary>Number of rows yielded before the invalid row is rejected.</summary>
    private const int YieldedRows = 2;

    /// <summary>Rejects a short or long row and disposes the producer for either writer.</summary>
    /// <param name="typed">Whether to use the typed worksheet writer.</param>
    /// <param name="longRow">Whether the invalid row has extra cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task WrongWidthDisposesProducerAndLeavesStreamOpen(bool typed, bool longRow)
    {
        var state = new ProducerState();
        ExcelWorksheet[] sheets =
        [
            new("Data", Rows(state, longRow)) { Table = new("Sensors", ["Id", "Value"]) },
        ];
        await using var stream = new MemoryStream();
        if (typed)
        {
            await Assert.That(async () => await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, CancellationToken.None)).Throws<InvalidDataException>();
        }
        else
        {
            await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None)).Throws<InvalidDataException>();
        }

        await Assert.That(state.Yielded).IsEqualTo(YieldedRows);
        await Assert.That(state.AdvancedPastInvalid).IsFalse();
        await Assert.That(state.Disposed).IsTrue();
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Yields a valid row followed by a row of the wrong width.</summary>
    /// <param name="state">Producer lifecycle state.</param>
    /// <param name="longRow">Whether the invalid row has an extra cell.</param>
    /// <returns>Worksheet data rows.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(ProducerState state, bool longRow)
    {
        await Task.CompletedTask;
        try
        {
            state.Yielded++;
            yield return [1, "valid"];
            state.Yielded++;
            yield return longRow ? [1, "invalid", true] : [1];
            state.AdvancedPastInvalid = true;
        }
        finally
        {
            state.Disposed = true;
        }
    }

    /// <summary>Records producer progress and cleanup.</summary>
    private sealed class ProducerState
    {
        /// <summary>Gets or sets the number of yielded rows.</summary>
        internal int Yielded { get; set; }

        /// <summary>Gets or sets whether enumeration advanced after the invalid row.</summary>
        internal bool AdvancedPastInvalid { get; set; }

        /// <summary>Gets or sets whether the enumerator was disposed.</summary>
        internal bool Disposed { get; set; }
    }
}
