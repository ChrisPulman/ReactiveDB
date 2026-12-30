// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Smoke;

namespace ReactiveDB.Tests;

/// <summary>Checks text and binary aliases against their canonical functions (STRINGS-17).</summary>
public sealed class StringAliasAcceptanceTests
{
    /// <summary>Alias calls generated from the shared cases.</summary>
    private const int AliasCalls = 173;

    /// <summary>Aliases return the canonical value, SQL type and diagnostic whatever the current culture is.</summary>
    /// <param name="culture">Culture with its own casing or number rules.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("tr-TR")]
    [Arguments("de-DE")]
    public async Task MatchCanonicalFunctions(string culture)
    {
        // The current culture belongs to this asynchronous flow, so parallel tests keep their own.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
        await Assert.That("i".ToUpper(CultureInfo.CurrentCulture)).IsEqualTo(culture == "tr-TR" ? "İ" : "I");
        var (compared, differences) = await StringAliasCases.CompareAsync(new Database().Current);
        await Assert.That(string.Join('\n', differences)).IsEqualTo(string.Empty);
        await Assert.That(compared).IsEqualTo(AliasCalls);
    }

    /// <summary>The function catalog lists every name used by the cases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesAreInTheCatalog()
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await foreach (var row in new Database().Current.QuerySql("SELECT function_name FROM reactivedb_functions()", CancellationToken.None))
        {
            _ = known.Add((string)row["function_name"]!);
        }

        foreach (var name in StringAliasCases.Names())
        {
            await Assert.That(known).Contains(name);
        }
    }
}
