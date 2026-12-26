// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV column names, type overrides and columns that keep the null marker.</summary>
public sealed class CsvColumnOptionTests
{
    /// <summary>Applies names, selected types and columns that keep the null marker as text.</summary>
    /// <param name="content">File text.</param>
    /// <param name="options">Reader options.</param>
    /// <param name="expected">Formatted rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id,zip\n1,00501\n", "types={'ZIP':'VARCHAR'}", "id=Int64:1;zip='00501'")]
    [Arguments("id,v\n1,2\n", "types={'v':'DECIMAL(10,2)'}, all_varchar=true", "id='1';v=Decimal:2.00")]
    [Arguments("id,v\n1,2\nx,3\n", "types={'id':'INTEGER'}, ignore_errors=true", "id=Int32:1;v=Int64:2")]
    [Arguments("id,v\n1,2\n", "names=['a','b'], types={'b':'INTEGER'}", "a=Int64:1;b=Int32:2")]
    [Arguments("1,2\n", "names=['a','b'], header=false", "a=Int64:1;b=Int64:2")]
    [Arguments("", "names=['a','b'], types={'b':'INTEGER'}", "")]
    [Arguments("1\n", "names=['a','b'], header=false, null_padding=true", "a=Int64:1;b=null")]
    [Arguments("id,v\n1,2\n", "names=['a','b'], all_varchar=true", "a='1';b='2'")]
    [Arguments("a,b\n,\nx,y\n", "force_not_null=['A']", "a='';b=null|a='x';b='y'")]
    [Arguments("a,b\nNA,NA\n", "force_not_null=['b'], nullstr='NA'", "a=null;b='NA'")]
    [Arguments("a,b\n1,2\n,3\n", "force_not_null=['a']", "a='1';b=Int64:2|a='';b=Int64:3")]
    [Arguments("a,b\n1,\n", "force_not_null=['b'], columns={'a':'INTEGER','b':'VARCHAR'}", "a=Int32:1;b=''")]
    [Arguments("a,b\n1,2\n3\n", "force_not_null=['b'], null_padding=true", "a=Int64:1;b=Int64:2|a=Int64:3;b=null")]
    [Arguments("a,b\n1,\n2,3\n", "force_not_null=['b'], types={'b':'INTEGER'}, ignore_errors=true", "a=Int64:2;b=Int32:3")]
    public async Task NamesTypesAndForceNotNull(string content, string options, string expected) =>
        await Assert.That(await CsvOptionFile.ReadAsync(content, options)).IsEqualTo(expected);

    /// <summary>Fails when a value or the number of columns does not fit the declaration.</summary>
    /// <param name="content">File text.</param>
    /// <param name="options">Reader options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id\nx\n", "types={'id':'INTEGER'}")]
    [Arguments("id\n\n", "types={'id':'INTEGER'}, force_not_null=['id']")]
    [Arguments("id,v\n1,2\n", "names=['a']")]
    [Arguments("id,v\n1,2\n", "names=['a','b','c']")]
    [Arguments("1,2\n", "names=['a','b','c'], header=false")]
    [Arguments("", "types={'id':'INTEGER'}")]
    public async Task MismatchFails(string content, string options) =>
        await Assert.That(async () => await CsvOptionFile.ReadAsync(content, options)).Throws<FormatException>();

    /// <summary>With a union by name, each name must exist in at least one file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionAppliesNamesToFilesThatHaveThem()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.csv"), "id,a\n1,\n");
        await File.WriteAllTextAsync(root.Combine("b.csv"), "id,b\n2,3\n");
        var rows = await CsvOptionFile.QueryAsync(root, "SELECT * FROM read_csv('*.csv', union_by_name=true, types={'b':'INTEGER'}, force_not_null=['a'])");
        await Assert.That(rows).IsEqualTo("id=Int64:1;a='';b=null|id=Int64:2;a=null;b=Int32:3");
        await Assert.That(async () => await CsvOptionFile.QueryAsync(root, "SELECT * FROM read_csv('*.csv', union_by_name=true, types={'c':'INTEGER'})"))
            .Throws<FormatException>();
    }
}
