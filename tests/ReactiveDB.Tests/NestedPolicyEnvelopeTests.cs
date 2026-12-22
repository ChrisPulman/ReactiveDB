// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks diagnostic paths for malformed persisted map entries.</summary>
public sealed class NestedPolicyEnvelopeTests
{
    /// <summary>Persisted map envelope property.</summary>
    private const string MapProperty = "$map";

    /// <summary>Reports the second malformed entry, including its containing field.</summary>
    /// <param name="nested">Whether the map belongs to a struct field.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MalformedSecondStoredEntryReportsPath(bool nested)
    {
        const string rootMessage = "Cannot convert nested value at $[2]. Invalid stored map entry.";
        const string nestedMessage = "Cannot convert nested value at $.field[2]. Invalid stored map entry.";
        foreach (var entry in new object?[] { null, new object?[] { "2" }, new object?[] { "2", "3", "4" } })
        {
            var envelope = new Dictionary<string, object?> { [MapProperty] = new object?[] { new object?[] { "1", "10" }, entry } };
            var column = new SqlColumn(nested ? "m STRUCT(field MAP(INTEGER, INTEGER))" : "m MAP(INTEGER, INTEGER)", [], []);
            object source = nested ? new Dictionary<string, object?> { ["field"] = envelope } : envelope;
            await Assert.That(() => column.ConvertValue(source)).Throws<FormatException>()
                .WithMessage(nested ? nestedMessage : rootMessage);
        }
    }
}
