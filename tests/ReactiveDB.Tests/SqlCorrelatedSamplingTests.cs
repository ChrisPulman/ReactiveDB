// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ensures a correlated lookup never freezes a sampled relation.</summary>
public sealed class SqlCorrelatedSamplingTests
{
    /// <summary>Only an unsampled equality may replace its input with a cached index.</summary>
    /// <param name="sql">Correlated input shape.</param>
    /// <param name="preserved">Whether the plan must enumerate its original source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT j FROM t WHERE j = a.i", false)]
    [Arguments("SELECT j FROM t WHERE j = a.i USING SAMPLE 50% (bernoulli)", true)]
    [Arguments("SELECT j FROM t TABLESAMPLE 2 ROWS WHERE j = a.i", true)]
    [Arguments("SELECT j FROM t CROSS JOIN u TABLESAMPLE 2 ROWS WHERE j = a.i", true)]
    public async Task EqualityInputAsync(string sql, bool preserved)
    {
        var statement = SqlGrammar.Parse(sql);
        var correlation = new SqlCorrelation(CancellationToken.None);
        _ = correlation.Capture<int>("a.i");
        var columns = new Dictionary<string, Func<int, object?>> { ["j"] = static row => row };
        var input = Enumerable.Range(0, 1).ToAsyncEnumerable();
        var result = correlation.Optimize(input, statement.Groups["filter"].Value, columns, statement);
        await Assert.That(ReferenceEquals(result, input)).IsEqualTo(preserved);
    }
}
