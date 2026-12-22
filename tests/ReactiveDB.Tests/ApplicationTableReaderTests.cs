// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed application table reader implementations.</summary>
public sealed class ApplicationTableReaderTests
{
    /// <summary>Rejects readers that return a null sequence or enumerator.</summary>
    /// <param name="nullSequence">Whether the reader returns a null sequence instead of a null enumerator.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task NullReaderComponent_ThrowsInvalidOperation(bool nullSequence)
    {
        ApplicationTableReader reader = nullSequence ? static (_, _) => null! : static (_, _) => new NullEnumerator();
        var function = new ApplicationTableFunction("app_rows", [], [new("value", typeof(int))], reader);
        var scan = new ApplicationTableScan([], [], [], null);

        var error = await Assert.That(async () => await SqlApplicationRows.Read(function, scan, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        var expected = nullSequence ? "Application table reader returned no sequence." : "Application table reader returned no enumerator.";
        await Assert.That(error!.Message).IsEqualTo(expected);
    }

    /// <summary>An intentionally malformed sequence returning no enumerator.</summary>
    private sealed class NullEnumerator : IAsyncEnumerable<IReadOnlyList<object?[]>>
    {
        /// <inheritdoc />
        public IAsyncEnumerator<IReadOnlyList<object?[]>> GetAsyncEnumerator(CancellationToken cancellationToken = default) => null!;
    }
}
