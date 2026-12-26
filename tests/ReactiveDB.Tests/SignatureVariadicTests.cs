// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the fixed prefix and repeated arguments independently.</summary>
public sealed class SignatureVariadicTests
{
    /// <summary>Only the required prefix contributes parameter labels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VariadicPrefixes()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var rows = await db.Current.QuerySql(
            "SELECT function_name, varargs, parameters FROM reactivedb_functions() WHERE function_name IN ('concat', 'concat_ws', 'json_array', 'json_object') ORDER BY function_name, varargs",
            token).ToArrayAsync(token);
        const int expectedCount = 5;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        int[] required = [1, 1, 2, 0, 0];
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["varargs"]).IsEqualTo(index == 1 ? "ANY[]" : "ANY");
            await Assert.That(((System.Collections.ICollection)rows[index]["parameters"]!).Count).IsEqualTo(required[index]);
        }
    }
}
