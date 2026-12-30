// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks global native signature inventory invariants.</summary>
public sealed class SignatureInventoryTests
{
    /// <summary>Function name ordinal.</summary>
    private const int NameColumn = 3;

    /// <summary>Function kind ordinal.</summary>
    private const int KindColumn = 5;

    /// <summary>Parameter name list ordinal.</summary>
    private const int ParametersColumn = 10;

    /// <summary>Parameter type list ordinal.</summary>
    private const int TypesColumn = 11;

    /// <summary>Native signature identity ordinal.</summary>
    private const int IdentityColumn = 16;

    /// <summary>Aliases point to canonical functions while primary spellings have no alias target.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CanonicalNames()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT DISTINCT function_name, alias_of FROM reactivedb_functions() WHERE function_name IN ('mean', 'power', 'datepart', 'array_agg') ORDER BY function_name",
            [["array_agg", "list"], ["datepart", "date_part"], ["mean", "avg"], ["power", "pow"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT DISTINCT function_name, alias_of FROM reactivedb_functions() "
            + "WHERE function_name IN ('str_split', 'substr', 'ord', 'base64', 'from_binary', 'lcase', 'lower', 'strpos', 'position') ORDER BY function_name",
            [["base64", "to_base64"], ["from_binary", "unbin"], ["lcase", "lower"], ["lower", null], ["ord", "unicode"],
                ["position", "instr"], ["str_split", "string_split"], ["strpos", "instr"], ["substr", "substring"]]);
    }

    /// <summary>Every overload has a unique identity and aligned parameter declarations.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InventoryHasUniqueOverloadsAndAlignedParameters()
    {
        var identities = new HashSet<object>();
        var overloads = new HashSet<(string Name, string Kind, string Types)>();
        var count = 0;
        foreach (var row in SqlBuiltInFunctions.Rows(CancellationToken.None))
        {
            var name = (string)row[NameColumn]!;
            var kind = (string)row[KindColumn]!;
            var parameters = (IReadOnlyList<string>)row[ParametersColumn]!;
            var types = (IReadOnlyList<string>)row[TypesColumn]!;
            await Assert.That(string.IsNullOrWhiteSpace(name)).IsFalse();
            await Assert.That(string.IsNullOrWhiteSpace(kind)).IsFalse();
            await Assert.That(parameters.Count).IsEqualTo(types.Count);
            await Assert.That(identities.Add(row[IdentityColumn]!)).IsTrue();
            var signature = (name.ToUpperInvariant(), kind.ToUpperInvariant(), string.Join("\u001f", types).ToUpperInvariant());
            await Assert.That((name, kind, Unique: overloads.Add(signature))).IsEqualTo((name, kind, Unique: true));
            for (var index = 0; index < parameters.Count; index++)
            {
                await Assert.That(string.IsNullOrWhiteSpace(parameters[index])).IsFalse();
                await Assert.That(string.IsNullOrWhiteSpace(types[index])).IsFalse();
            }

            count++;
        }

        await Assert.That(count).IsGreaterThan(0);
    }

    /// <summary>Cancellation is checked before the first row and between successive signatures.</summary>
    /// <param name="cancelBeforeFirst">Whether cancellation precedes the first move.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InventoryObservesCancellation(bool cancelBeforeFirst)
    {
        using var cancellation = new CancellationTokenSource();
        using var rows = SqlBuiltInFunctions.Rows(cancellation.Token).GetEnumerator();
        if (!cancelBeforeFirst)
        {
            await Assert.That(rows.MoveNext()).IsTrue();
        }

        await cancellation.CancelAsync();
        await Assert.That(() => rows.MoveNext()).Throws<OperationCanceledException>();
    }
}
