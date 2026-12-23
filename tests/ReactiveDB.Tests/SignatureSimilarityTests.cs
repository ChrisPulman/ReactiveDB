// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks executable edit, similarity and pathname signature metadata.</summary>
public sealed class SignatureSimilarityTests
{
    /// <summary>Finds every supported arity for representative native functions.</summary>
    /// <param name="name">Catalog function name.</param>
    /// <param name="type">Declared result type.</param>
    /// <param name="count">Expected overload count.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("levenshtein", "BIGINT", 1)]
    [Arguments("editdist3", "BIGINT", 1)]
    [Arguments("jaro_similarity", "DOUBLE", 2)]
    [Arguments("jaccard", "DOUBLE", 1)]
    [Arguments("parse_path", "VARCHAR[]", 2)]
    [Arguments("parse_filename", "VARCHAR", 4)]
    public async Task MetadataIncludesImplementedArities(string name, string type, int count)
    {
        var rows = await new Database().Current.QuerySql(
            $"SELECT return_type FROM reactivedb_functions() WHERE function_name = '{name}'",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            await Assert.That(row["return_type"]).IsEqualTo(type);
        }
    }

    /// <summary>Executes representative aliases and optional arguments.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RegisteredFunctionsExecute()
    {
        const long distance = 3;
        const string sql = "SELECT editdist3('kitten','sitting'), jaro_similarity('same','same',0.5), "
            + "parse_filename('dir/file.csv',true,'forward_slash'), parse_path('a/b','forward_slash')[2]";
        await GroupingAssertions.CheckAsync(sql, [[distance, 1D, "file", "b"]]);
    }
}
