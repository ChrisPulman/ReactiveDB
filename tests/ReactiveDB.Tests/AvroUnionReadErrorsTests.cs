// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed union branch indices and truncated wire values.</summary>
public sealed class AvroUnionReadErrorsTests
{
    /// <summary>Three-branch field schema.</summary>
    private const string General = """["null","int","string"]""";

    /// <summary>Nullable pair with null in the first position.</summary>
    private const string Nullable = """["null","string"]""";

    /// <summary>Nullable pair with null in the second position.</summary>
    private const string NullableReversed = """["string","null"]""";

    /// <summary>Singleton field schema.</summary>
    private const string Singleton = """["int"]""";

    /// <summary>Rejects invalid signed indices and string lengths that exceed the block.</summary>
    /// <param name="schema">Field union schema.</param>
    /// <param name="hex">Independently encoded record datum.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(General, "01")]
    [Arguments(General, "06")]
    [Arguments(General, "08")]
    [Arguments(General, "8080808020")]
    [Arguments(General, "FEFFFFFFFFFFFFFFFF01")]
    [Arguments(Nullable, "01")]
    [Arguments(Nullable, "04")]
    [Arguments(Nullable, "8080808020")]
    [Arguments(NullableReversed, "04")]
    [Arguments(Singleton, "02")]
    [Arguments(General, "040661")]
    [Arguments(Nullable, "020661")]
    [Arguments(NullableReversed, "000661")]
    public async Task RejectsInvalidIndicesOrLengths(string schema, string hex)
    {
        foreach (var logical in new[] { false, true })
        {
            await using var stream = AvroFixture.Open(schema, Convert.FromHexString(hex));
            var rows = logical ? AvroFile.ReadLogicalAsync(stream, CancellationToken.None) : AvroFile.ReadAsync(stream, CancellationToken.None);
            await Assert.That(async () => await rows.ToArrayAsync()).Throws<InvalidDataException>();
            await Assert.That(stream.CanRead).IsTrue();
        }
    }

    /// <summary>Reports truncated tags and selected-branch data without closing the source.</summary>
    /// <param name="schema">Field union schema.</param>
    /// <param name="hex">Truncated encoded record datum.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(General, "")]
    [Arguments(General, "80")]
    [Arguments(General, "8080")]
    [Arguments(General, "02")]
    [Arguments(Singleton, "00")]
    public async Task TruncatedTagOrPayload(string schema, string hex)
    {
        foreach (var logical in new[] { false, true })
        {
            await using var stream = AvroFixture.Open(schema, Convert.FromHexString(hex));
            var rows = logical ? AvroFile.ReadLogicalAsync(stream, CancellationToken.None) : AvroFile.ReadAsync(stream, CancellationToken.None);
            await Assert.That(async () => await rows.ToArrayAsync()).Throws<EndOfStreamException>();
            await Assert.That(stream.CanRead).IsTrue();
        }
    }
}
