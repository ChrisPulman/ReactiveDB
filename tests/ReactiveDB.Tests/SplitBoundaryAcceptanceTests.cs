// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the complete STRINGS-06 delimiter boundary vector.</summary>
public sealed class SplitBoundaryAcceptanceTests
{
    /// <summary>Leading, adjacent and trailing delimiters retain empty fields.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PreservesBoundaryFields() =>
        GroupingAssertions.CheckAsync("SELECT to_json(string_split(',a,,', ',')), split_part('a,b', ',', -1)", [["[\"\",\"a\",\"\",\"\"]", "b"]]);

    /// <summary>A zero position raises the specified invalid-argument error.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsZeroPosition()
    {
        var error = await Assert.That(static async () => await new Database().Current.QuerySql("SELECT split_part('a,b', ',', 0)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("A split_part position counts from 1, or from -1 at the end. It cannot be 0.");
    }
}
