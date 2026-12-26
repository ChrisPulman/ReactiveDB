// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that invalid, unknown and contradictory CSV column and dialect options fail.</summary>
public sealed class CsvOptionValidationTests
{
    /// <summary>Rejects malformed values, repeated options and repeated names before a file is opened.</summary>
    /// <param name="options">Invalid reader options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("types={}")]
    [Arguments("types=['INTEGER']")]
    [Arguments("types={'id':'INTEGER','ID':'BIGINT'}")]
    [Arguments("types={'id':'NOT_A_TYPE'}")]
    [Arguments("types={'id':'INTEGER NOT NULL'}")]
    [Arguments("types={'id':'INTEGER'}, TYPES={'id':'INTEGER'}")]
    [Arguments("names='id'")]
    [Arguments("names=['id'")]
    [Arguments("names=[]")]
    [Arguments("names=['']")]
    [Arguments("names=[id]")]
    [Arguments("names=['id\0']")]
    [Arguments("names=['id','ID']")]
    [Arguments("names=['id'], names=['id']")]
    [Arguments("force_not_null=true")]
    [Arguments("force_not_null=['id','Id']")]
    [Arguments("force_not_null=['id'], FORCE_NOT_NULL=['id']")]
    [Arguments("comment=''")]
    [Arguments("comment='--'")]
    [Arguments("comment=1")]
    [Arguments("comment='#', comment=';'")]
    [Arguments("dateformat=''")]
    [Arguments("dateformat='%Q'")]
    [Arguments("dateformat='%'")]
    [Arguments("dateformat='%d', dateformat='%d'")]
    [Arguments("timestampformat=''")]
    [Arguments("timestampformat='%Q'")]
    [Arguments("timestampformat=1")]
    [Arguments("timestampformat='%c', TIMESTAMPFORMAT='%c'")]
    [Arguments("auto_detect='true'")]
    [Arguments("auto_detect=1")]
    [Arguments("auto_detect=true, auto_detect=false")]
    [Arguments("columns={'id':'INTEGER'}, names=['id']")]
    [Arguments("columns={'id':'INTEGER'}, types={'id':'BIGINT'}")]
    [Arguments("dialect='excel'")]
    public async Task InvalidOptionsFail(string options) =>
        await Assert.That(() => SqlFileOptions.Parse($"'data.csv', {options}")).Throws<FormatException>();

    /// <summary>Rejects names that no input has, and names the missing column.</summary>
    /// <param name="options">Options with an unknown name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("types={'id':'INTEGER','missing':'DATE'}")]
    [Arguments("force_not_null=['id','missing']")]
    [Arguments("names=['a','b'], types={'missing':'DATE'}")]
    [Arguments("columns={'a':'INTEGER','b':'VARCHAR'}, force_not_null=['missing']")]
    [Arguments("auto_detect=true, types={'missing':'DATE'}")]
    public async Task UnknownNamesFail(string options)
    {
        var error = await Assert.That(async () => await CsvOptionFile.ReadAsync("id,name\n1,Ada\n", options)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("'missing'");
    }

    /// <summary>Rejects a comment character that already has a meaning.</summary>
    /// <param name="options">Conflicting syntax.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("comment=','")]
    [Arguments("comment='\"'")]
    [Arguments("comment='!', escape='!'")]
    [Arguments("comment='#', nullstr='#N/A'")]
    [Arguments("comment='\n'")]
    public async Task ConflictingCommentFails(string options) =>
        await Assert.That(async () => await CsvOptionFile.ReadAsync("id\n1\n", options)).Throws<FormatException>();

    /// <summary>Rejects the options for readers of other formats.</summary>
    /// <param name="option">CSV option.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("types={'id':'INTEGER'}")]
    [Arguments("names=['id']")]
    [Arguments("force_not_null=['id']")]
    [Arguments("comment='#'")]
    [Arguments("dateformat='%d/%m/%Y'")]
    [Arguments("timestampformat='%c'")]
    [Arguments("auto_detect=false")]
    public async Task OtherReadersRejectOptions(string option)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.json"), "[{\"id\":1}]");
        await Assert.That(async () => await CsvOptionFile.QueryAsync(root, $"SELECT * FROM read_json('data.json', {option})")).Throws<FormatException>();
    }
}
