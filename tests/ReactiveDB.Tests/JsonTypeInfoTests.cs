// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON metadata independently of runtime storage representation.</summary>
public sealed class JsonTypeInfoTests
{
    /// <summary>Preserves document declarations in nested types.</summary>
    /// <param name="declaration">Declared SQL type.</param>
    /// <param name="expected">Canonical name.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("json", "JSON")]
    [Arguments("Json[][2]", "JSON[][2]")]
    [Arguments("STRUCT(payload json)", "STRUCT(payload JSON)")]
    public async Task Describe(string declaration, string expected)
    {
        var type = SqlTypeInfo.Describe(declaration);
        await Assert.That(type.Name).IsEqualTo(expected);
    }
}
