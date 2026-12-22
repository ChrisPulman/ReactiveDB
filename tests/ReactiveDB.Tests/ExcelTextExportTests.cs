// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises text preservation through XLSX export and import.</summary>
public sealed class ExcelTextExportTests
{
    /// <summary>Preserves XML characters, Unicode, whitespace and escape-like text.</summary>
    /// <param name="value">Text to write and read.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("<tag attr=\"a&b\">'text'</tag>")]
    [Arguments("café 漢字 😀 e\u0301")]
    [Arguments("  leading and trailing  ")]
    [Arguments("\tline\nnext\t")]
    [Arguments("before\rafter\r\nend")]
    [Arguments("_x000D_")]
    [Arguments("_x005F_")]
    [Arguments("_x0041__x0042_")]
    [Arguments("_x005F_x000D_")]
    [Arguments("__x000D__x000D_")]
    [Arguments("_X000D_ _x000d_ _x00G0_ _x000_ _x00000_ x000D_")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PreservesText(string value) => RoundTripsAsync(value);

    /// <summary>Preserves text at Excel's maximum cell text length.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreservesMaximumLengthText()
    {
        const int maximumLength = 32_767;
        const string suffix = "_x000D_\r";
        var value = new string('a', maximumLength - suffix.Length) + suffix;
        await RoundTripsAsync(value);
    }

    /// <summary>Writes a single text cell and verifies the imported value.</summary>
    /// <param name="value">Expected text.</param>
    /// <returns>Completion.</returns>
    private static async Task RoundTripsAsync(string value)
    {
        await using var stream = new MemoryStream();
        object?[][] rows = [[value]];
        await ExcelWorkbook.WriteAsync(stream, rows.ToAsyncEnumerable());
        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0].Length).IsEqualTo(1);
        await Assert.That(actual[0][0]).IsEqualTo(value);
    }
}
