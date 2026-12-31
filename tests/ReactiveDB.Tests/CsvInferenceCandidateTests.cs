// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks configured CSV inference candidates and quoted null recognition.</summary>
public sealed class CsvInferenceCandidateTests
{
    /// <summary>Restricts inference while preserving exact values and stable selection order.</summary>
    /// <param name="content">CSV source.</param>
    /// <param name="options">Reader settings.</param>
    /// <param name="expected">Formatted records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("v\n1\n2\n", "auto_type_candidates=['DOUBLE']", "v=Double:1|v=Double:2")]
    [Arguments("v\n1\n2\n", "auto_type_candidates=['VARCHAR','BIGINT']", "v=Int64:1|v=Int64:2")]
    [Arguments("v\n1\n2.5\n", "auto_type_candidates=['BIGINT']", "v='1'|v='2.5'")]
    [Arguments("v\n9007199254740993\n", "auto_type_candidates=['DOUBLE']", "v='9007199254740993'")]
    [Arguments("v\ntrue\nfalse\n", "auto_type_candidates=['BOOLEAN']", "v=Boolean:True|v=Boolean:False")]
    [Arguments("v\ntrue\n1\n", "auto_type_candidates=['BOOLEAN']", "v='true'|v='1'")]
    [Arguments("v\n\n", "auto_type_candidates=['BIGINT']", "v=null")]
    [Arguments("v\n1\n", "auto_type_candidates=['DOUBLE'], all_varchar=true", "v='1'")]
    [Arguments("v\n1\n", "auto_type_candidates=['VARCHAR']", "v='1'")]
    [Arguments("v\n2026-12-31\n", "auto_type_candidates=['DATE']", "v=DateOnly:2026-12-31")]
    [Arguments("v\n31/12/2026\n", "auto_type_candidates=['DATE'], dateformat='%d/%m/%Y'", "v=DateOnly:2026-12-31")]
    [Arguments("v\n2026-12-31T12:30:00\n", "auto_type_candidates=['TIMESTAMP']", "v=DateTime:2026-12-31T12:30:00")]
    [Arguments("v\n31/12/2026 12:30:00\n", "auto_type_candidates=['TIMESTAMP'], timestampformat='%d/%m/%Y %H:%M:%S'", "v=DateTime:2026-12-31T12:30:00")]
    [Arguments("v\n12:30:00\n", "auto_type_candidates=['TIME']", "v=TimeOnly:12:30")]
    public async Task RestrictsInference(string content, string options, string expected) =>
        await Assert.That(await CsvOptionFile.ReadAsync(content, options)).IsEqualTo(expected);

    /// <summary>Applies quoted null recognition before inference and preserves forced text columns.</summary>
    /// <param name="options">Reader settings.</param>
    /// <param name="expected">Formatted records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("nullstr='NA'", "a='NA';b='NA'|a=null;b=null")]
    [Arguments("nullstr='NA', allow_quoted_nulls=false", "a='NA';b='NA'|a=null;b=null")]
    [Arguments("nullstr='NA', allow_quoted_nulls=true", "a=null;b=null|a=null;b=null")]
    [Arguments("nullstr='NA', allow_quoted_nulls=true, force_not_null=['b']", "a=null;b='NA'|a=null;b='NA'")]
    public async Task RecognizesQuotedNulls(string options, string expected) =>
        await Assert.That(await CsvOptionFile.ReadAsync("a,b\n\"NA\",\"NA\"\nNA,NA\n", options)).IsEqualTo(expected);

    /// <summary>Rejects invalid candidate lists and quoted-null flags during binding.</summary>
    /// <param name="options">Invalid settings.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("auto_type_candidates=[]")]
    [Arguments("auto_type_candidates=['UNKNOWN']")]
    [Arguments("auto_type_candidates=['BIGINT','bigint']")]
    [Arguments("auto_type_candidates='BIGINT'")]
    [Arguments("allow_quoted_nulls='yes'")]
    public async Task RejectsInvalidOptions(string options) =>
        await Assert.That(async () => await CsvOptionFile.ReadAsync("v\n1\n", options)).Throws<FormatException>();
}
