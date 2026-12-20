// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies invalid typed SQL macro declarations and arguments.</summary>
public sealed class SqlMacroTypedErrorTests
{
    /// <summary>A typed identity macro used to test conversion failures.</summary>
    private const string TypedIdentity = "CREATE MACRO typed_identity(x INTEGER) AS x";

    /// <summary>Rejects unsupported or malformed type declarations and invalid parameter ordering.</summary>
    /// <param name="definition">Invalid macro definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO m(x UNKNOWN_TYPE) AS x")]
    [Arguments("CREATE MACRO m(x INTEGER suffix) AS x")]
    [Arguments("CREATE MACRO m(x INTEGER; DROP TABLE items) AS x")]
    [Arguments("CREATE MACRO m(x INTEGER, X VARCHAR) AS x")]
    [Arguments("CREATE MACRO m(x INTEGER := 1, y VARCHAR) AS y")]
    [Arguments("CREATE MACRO m(x INTEGER := 1, y) AS y")]
    public async Task RejectsInvalidTypedDeclarations(string definition) =>
        _ = await Assert.That(() => SqlMacro.Parse(definition)).Throws<FormatException>();

    /// <summary>Invalid supplied and default values fail when converted to the declared type.</summary>
    /// <param name="setup">Macro definition.</param>
    /// <param name="query">Call to evaluate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TypedIdentity, "SELECT typed_identity('not an integer')")]
    [Arguments(TypedIdentity, "SELECT typed_identity(x := 'not an integer')")]
    [Arguments("CREATE MACRO typed_default(x INTEGER := 'not an integer') AS x", "SELECT typed_default()")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidConversions(string setup, string query) => RejectsAsync(setup, query, typeof(FormatException));

    /// <summary>A rejected replacement leaves the original typed macro callable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedReplacementPreservesOriginal()
    {
        const string replacement = "CREATE OR REPLACE MACRO typed_identity(x INTEGER suffix) AS x + 1";
        const string query = "SELECT typed_identity(7) AS v";
        const string expected = "7";
        var database = new Database();
        await SetupAsync(database, TypedIdentity);

        _ = await Assert.That(async () => await RunAsync(database, replacement)).Throws<FormatException>();
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
    }
}
