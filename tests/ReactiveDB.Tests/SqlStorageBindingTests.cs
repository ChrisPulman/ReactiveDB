// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks storage object arguments before source resolution.</summary>
public sealed class SqlStorageBindingTests
{
    /// <summary>Rejects malformed identifiers and SQL fragments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsMalformedObjectArguments()
    {
        string[] names = [string.Empty, " ", ".table", "table.", "a..b", "a.b.c.d", "\"unterminated", "\"a\"\"", "\"\"",
            "table; DROP TABLE users", "table --comment", "table/*comment*/", "table WHERE true", "table()", "1table", "'table'", "\"a\"tail", "\"a\0b\""];
        foreach (var name in names)
        {
            await Assert.That(() => SqlStorageBinding.Resolve(name, false, static _ => throw new InvalidOperationException("Resolver must not run."))).Throws<FormatException>();
        }
    }
}
