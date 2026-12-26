// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>Interactive interruption restores the prompt and leaves the session usable.</summary>
public sealed class ShellInteractiveTests
{
    /// <summary>An interactive interrupt restores the prompt and a subsequent query succeeds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InterruptedQueryRestoresPrompt()
    {
        using var interrupt = new ShellInterrupt(true);
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var diagnostics = new StringWriter(CultureInfo.InvariantCulture);
        using var input = new InterruptingReader(interrupt);
        var code = await ShellApplication.RunAsync(["-no-init"], input, output, diagnostics, interrupt, CancellationToken.None);
        await Assert.That(code).IsEqualTo(0);
        await Assert.That(diagnostics.ToString().Contains("Query interrupted.", StringComparison.Ordinal)).IsTrue();
        await Assert.That(output.ToString().Contains('7')).IsTrue();
    }

    /// <summary>Delivers an interrupt during terminal input before supplying the recovery query.</summary>
    /// <param name="interrupt">Terminal controller.</param>
    private sealed class InterruptingReader(ShellInterrupt interrupt) : TextReader
    {
        /// <summary>Number of completed input requests.</summary>
        private int _reads;

        /// <inheritdoc/>
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = _reads;
            _reads++;
            if (read == 0)
            {
                var active = interrupt.QueryToken;
                interrupt.Cancel();
                active.ThrowIfCancellationRequested();
            }

            return ValueTask.FromResult(read == 1 ? "SELECT 7 AS recovered;" : null);
        }
    }
}
