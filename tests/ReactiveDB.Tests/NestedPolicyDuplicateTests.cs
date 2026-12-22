// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks rejection of structure fields duplicated under case insensitive matching.</summary>
public sealed class NestedPolicyDuplicateTests
{
    /// <summary>First source field value.</summary>
    private const int FirstValue = 1;

    /// <summary>Second source field value.</summary>
    private const int SecondValue = 2;

    /// <summary>Rejects duplicate source names at the root conversion path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConvertValue_DuplicateRootFields_ReportsRootPath()
    {
        var column = new SqlColumn("value STRUCT(x INTEGER, y INTEGER)", [], []);
        var source = new Dictionary<string, object?>(StringComparer.Ordinal) { ["x"] = FirstValue, ["X"] = SecondValue };
        var error = await Assert.That(() => column.ConvertValue(source)).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $. Duplicate structure field.");
    }

    /// <summary>Rejects duplicate source names inside a nested structure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConvertValue_DuplicateNestedFields_ReportsNestedPath()
    {
        var column = new SqlColumn("value STRUCT(outer STRUCT(x INTEGER, y INTEGER))", [], []);
        var source = new Dictionary<string, object?>(StringComparer.Ordinal) { ["outer"] = new Dictionary<string, object?>(StringComparer.Ordinal) { ["x"] = FirstValue, ["X"] = SecondValue } };
        var error = await Assert.That(() => column.ConvertValue(source)).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.outer. Duplicate structure field.");
    }
}
