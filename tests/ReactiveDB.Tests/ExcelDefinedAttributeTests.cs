// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks defined-name scope and hidden attribute validation.</summary>
public sealed class ExcelDefinedAttributeTests
{
    /// <summary>Explicit and convenience overloads.</summary>
    private static readonly bool[] Overloads = [false, true];

    /// <summary>Invalid or out-of-range local sheet identifiers fail on both overloads.</summary>
    /// <param name="localSheetId">Malformed or unavailable zero-based worksheet index.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("-1")]
    [Arguments("-2")]
    [Arguments("2")]
    [Arguments("3")]
    [Arguments("1.0")]
    [Arguments("0x1")]
    [Arguments("not-a-number")]
    [Arguments("4294967296")]
    [Arguments("18446744073709551616")]
    public async Task RejectsInvalidLocalSheetId(string localSheetId)
    {
        var names = $"<definedName name='item' localSheetId='{localSheetId}'>Data!$A$1</definedName>";
        foreach (var withToken in Overloads)
        {
            await using var stream = ExcelDefinedFixture.Create(names);
            await Assert.That(async () => await ReadAsync(stream, withToken)).Throws<InvalidDataException>();
            await Assert.That(stream.CanRead).IsTrue();
        }
    }

    /// <summary>Only the defined hidden-attribute spellings are accepted.</summary>
    /// <param name="hidden">Invalid hidden attribute.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("yes")]
    [Arguments("2")]
    [Arguments("-1")]
    [Arguments("+1")]
    [Arguments("0.0")]
    [Arguments("TRUE")]
    [Arguments("False")]
    [Arguments(" true")]
    [Arguments("false ")]
    public async Task RejectsInvalidHidden(string hidden)
    {
        var names = $"<definedName name='item' hidden='{hidden}'>Data!$A$1</definedName>";
        foreach (var withToken in Overloads)
        {
            await using var stream = ExcelDefinedFixture.Create(names);
            await Assert.That(async () => await ReadAsync(stream, withToken)).Throws<InvalidDataException>();
            await Assert.That(stream.CanRead).IsTrue();
        }
    }

    /// <summary>Both valid local indexes resolve to the exact sheet name.</summary>
    /// <param name="localSheetId">Zero-based worksheet index.</param>
    /// <param name="scope">Expected worksheet name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0", "Data")]
    [Arguments("1", "O'Brien 2")]
    public async Task ResolvesLocalScope(string localSheetId, string scope)
    {
        var names = $"<definedName name='item' localSheetId='{localSheetId}'>Data!$A$1</definedName>";
        foreach (var withToken in Overloads)
        {
            await using var stream = ExcelDefinedFixture.Create(names);
            var result = await ReadAsync(stream, withToken);
            await Assert.That(result.Count).IsEqualTo(1);
            await Assert.That(result[0].Scope).IsEqualTo(scope);
            await Assert.That(result[0].IsHidden).IsFalse();
            await Assert.That(stream.CanRead).IsTrue();
        }
    }

    /// <summary>Accepted hidden attribute values decode to their corresponding booleans.</summary>
    /// <param name="hidden">Valid hidden attribute.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("false", false)]
    [Arguments("0", false)]
    [Arguments("true", true)]
    [Arguments("1", true)]
    public async Task ReadsHidden(string hidden, bool expected)
    {
        var names = $"<definedName name='item' hidden='{hidden}'>Data!$A$1</definedName>";
        foreach (var withToken in Overloads)
        {
            await using var stream = ExcelDefinedFixture.Create(names);
            var result = await ReadAsync(stream, withToken);
            await Assert.That(result.Count).IsEqualTo(1);
            await Assert.That(result[0].IsHidden).IsEqualTo(expected);
            await Assert.That(result[0].Scope).IsNull();
            await Assert.That(stream.CanRead).IsTrue();
        }
    }

    /// <summary>Calls the requested defined-name reader overload.</summary>
    /// <param name="stream">Workbook source.</param>
    /// <param name="withToken">Whether to pass an explicit cancellation token.</param>
    /// <returns>Defined-name records.</returns>
    private static Task<IReadOnlyList<ExcelDefinedName>> ReadAsync(Stream stream, bool withToken) => withToken
        ? ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None)
        : ExcelWorkbook.ReadDefinedNamesAsync(stream);
}
