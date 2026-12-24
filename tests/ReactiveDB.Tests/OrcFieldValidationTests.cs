// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager validation for nested ORC field projections.</summary>
public sealed class OrcFieldValidationTests
{
    /// <summary>Maximum permitted number of path segments.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Rejects invalid paths before returning either reader.</summary>
    /// <param name="batches">Whether to request batches instead of rows.</param>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidPathsFailSynchronously(bool batches)
    {
        await using var source = new MemoryStream();
        OrcReadOptions[] invalid =
        [
            new() { FieldPaths = [null!] },
            new() { FieldPaths = [[]] },
            new() { FieldPaths = [["a", null!]] },
            new() { FieldPaths = [["a", "b"], ["a", "b"]] },
            new() { FieldPaths = [["a"], ["a", "b"]] },
            new() { FieldPaths = [["a", "b"], ["a"]] },
            new() { FieldPaths = [Path(MaximumDepth + 1)] },
            new() { Columns = [], FieldPaths = [] },
            new() { Columns = ["a"], FieldPaths = [["a"]] },
        ];
        foreach (var options in invalid)
        {
            await Assert.That(() => Open(source, options, batches)).Throws<ArgumentException>();
        }

        await Assert.That(source.Position).IsEqualTo(0L);
    }

    /// <summary>Accepts the exact depth limit, empty projection and case-sensitive or empty names.</summary>
    /// <param name="batches">Whether to request batches instead of rows.</param>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ValidPathsAreAcceptedWithoutReading(bool batches)
    {
        await using var source = new MemoryStream();
        Open(source, new OrcReadOptions { FieldPaths = [Path(MaximumDepth)] }, batches);
        Open(source, new OrcReadOptions { FieldPaths = [] }, batches);
        Open(source, new OrcReadOptions { FieldPaths = [["a"], ["A"], [string.Empty, "leaf"]] }, batches);
        await Assert.That(source.Position).IsEqualTo(0L);
    }

    /// <summary>Preserves eager validation of other options when nested paths are specified.</summary>
    /// <param name="batches">Whether to request batches instead of rows.</param>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidWindowOrBudgetFailsSynchronously(bool batches)
    {
        await using var source = new MemoryStream();
        OrcReadOptions[] invalid =
        [
            new() { FieldPaths = [["a"]], Offset = -1 },
            new() { FieldPaths = [["a"]], Limit = -1 },
            new() { FieldPaths = [["a"]], MaximumDecodedStripeBytes = 0 },
        ];
        foreach (var options in invalid)
        {
            await Assert.That(() => Open(source, options, batches)).Throws<ArgumentOutOfRangeException>();
        }

        await Assert.That(source.Position).IsEqualTo(0L);
    }

    /// <summary>Creates a nested path of the requested depth.</summary>
    /// <param name="length">Number of path segments.</param>
    /// <returns>A path with repeated field names.</returns>
    private static string[] Path(int length)
    {
        var segments = new string[length];
        Array.Fill(segments, "a");
        return segments;
    }

    /// <summary>Invokes the chosen public reader without enumerating it.</summary>
    /// <param name="source">Caller-owned source.</param>
    /// <param name="options">Requested projection and limits.</param>
    /// <param name="batches">Whether to create a batch reader.</param>
    private static void Open(Stream source, OrcReadOptions options, bool batches)
    {
        if (batches)
        {
            _ = OrcFile.ReadBatchesAsync(source, options, CancellationToken.None);
        }
        else
        {
            _ = OrcFile.ReadAsync(source, options, CancellationToken.None);
        }
    }
}
