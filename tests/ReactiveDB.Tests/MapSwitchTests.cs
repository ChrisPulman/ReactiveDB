// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Map lookup aliases preserve missing and present null distinctions.</summary>
public sealed class MapSwitchTests
{
    /// <summary>Missing key default.</summary>
    private const int MissingDefault = 7;

    /// <summary>Nested key value.</summary>
    private const int NestedValue = 2;

    /// <summary>Checks default selection and nested keys.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Lookup() => GroupingAssertions.CheckAsync(
        "SELECT switch('a',map(['a'],[NULL]),7),switch('b',map(['a'],[NULL]),7),switch('b',map()),switch('a',map(['a'],[1])),switch(NULL,map()),switch('a',NULL),switch([1],map([[1]],[2])),len(map_extract(map(['a'],[NULL]),'a')),len(map_extract(map(['a'],[NULL]),'b'))",
        [[null, MissingDefault, null, 1, null, null, NestedValue, 1L, 0L]]);

    /// <summary>Rejects malformed aliases.</summary>
    /// <param name="expression">Invalid SQL.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("switch()")]
    [Arguments("switch(1)")]
    [Arguments("switch(1,map(),2,3)")]
    [Arguments("switch(1,2)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
