// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Checks how conditions and defaults are read in the form in which SQL Server stores them.</summary>
public sealed class SqlServerWordsTests
{
    /// <summary>Name of the checked column.</summary>
    private const string Column = "state";

    /// <summary>Conditions limit the sample values although the server changed their form.</summary>
    /// <param name="condition">Stored condition.</param>
    /// <param name="expected">Smallest number, largest number and allowed values.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("[state]='paid' OR [state]='new'", "||paid,new")]
    [Arguments("[state]=N'größer' OR [state]=N'it''s'", "||größer,it's")]
    [Arguments("[state]=(2) OR [state]=(1)", "||2,1")]
    [Arguments("[state]>=(1) AND [state]<=(5)", "1|5|")]
    [Arguments("[state]='paid' OR [other]='new'", "||")]
    [Arguments("[state]='paid' OR [state]<>'new'", "||")]
    [Arguments("[state] IN ('a', 'b')", "||a,b")]
    public async Task ConditionsLimitSamples(string condition, string expected)
    {
        var column = new ColumnModel(Column, "nvarchar(10)");
        var limits = SampleLimits.Read(new(new(CatalogKind.Table, "orders"), [column], [], [], [new("allowed", condition)], []), column);
        var numbers = string.Create(CultureInfo.InvariantCulture, $"{limits.First}|{limits.Last}");
        await Assert.That($"{numbers}|{string.Join(',', limits.Choices ?? [])}").IsEqualTo(expected);
    }

    /// <summary>A national text is one word, whose letter before the quote does not belong to it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NationalTextsAreOneWord()
    {
        const string sql = "[na]]me] = N'it''s' AND n = 'x'";
        var tokens = StoredToken.Read(sql);
        await Assert.That(string.Join('|', tokens.ConvertAll(static token => token.Text))).IsEqualTo("na]me|=|'it''s'|AND|n|=|'x'");
        await Assert.That(sql[tokens[2].Start..tokens[2].End]).IsEqualTo("N'it''s'");
    }

    /// <summary>Texts of a condition get the letter for national texts only where the target needs it.</summary>
    /// <param name="condition">Stored condition.</param>
    /// <param name="isNational">Whether the target is SQL Server.</param>
    /// <param name="expected">Condition for the target.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("state = 'größer'", true, "state = N'größer'")]
    [Arguments("state = 'plain'", true, "state = 'plain'")]
    [Arguments("state = N'größer'", false, "state = 'größer'")]
    public async Task ConditionsKeepTheirLetters(string condition, bool isNational, string expected) =>
        await Assert.That(PortableSql.Convert(condition, static name => name, isNational)).IsEqualTo(expected);

    /// <summary>Defaults move between products without losing letters.</summary>
    /// <param name="value">Default of the source.</param>
    /// <param name="toServer">Whether the target is SQL Server.</param>
    /// <param name="expected">Default of the copy.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("N'größer'", false, "'größer'")]
    [Arguments("N'größer'", true, "N'größer'")]
    [Arguments("'größer'", true, "N'größer'")]
    [Arguments("'plain'", true, "'plain'")]
    public async Task DefaultsKeepTheirLetters(string value, bool toServer, string expected)
    {
        var (provider, type) = toServer ? (ProviderDialect.SqlServer, "nvarchar(20)") : (null, "VARCHAR");
        await Assert.That(ColumnDefaults.Portable(value, type, provider)).IsEqualTo(expected);
    }

    /// <summary>The sequence behind a default is found in the words of every source.</summary>
    /// <param name="value">Default.</param>
    /// <param name="expected">Name of the sequence, or null.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("NEXT VALUE FOR [dbo].[order ]] numbers]", "order ] numbers")]
    [Arguments("next value for numbers", "numbers")]
    [Arguments("nextval('numbers')", "numbers")]
    [Arguments("nextval('sales.\"Numbers\"'::regclass)", "Numbers")]
    [Arguments("'next value for numbers'", null)]
    [Arguments(null, null)]
    public async Task SequencesAreFound(string? value, string? expected)
    {
        await Assert.That(PortableDefault.SequenceOf(value)).IsEqualTo(expected);
        await Assert.That(PortableDefault.IsNumbered(value)).IsEqualTo(expected is not null);
    }

    /// <summary>The number that the server gives to a changed row has one name, is stored as bytes and is never written.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RowVersionsBelongToTheServer()
    {
        await Assert.That(SqlServerTypes.Same("timestamp", ColumnModel.RowVersion)).IsTrue();
        await Assert.That(new ColumnModel(Column, ColumnModel.RowVersion, true).IsWritten).IsTrue();
        await Assert.That(new ColumnModel(Column, "int", true, Computed: "1").IsWritten).IsTrue();
        await Assert.That(new ColumnModel(Column, "binary(8)", true).IsWritten).IsFalse();
    }
}
