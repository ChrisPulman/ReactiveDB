// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests parsing and validation of attachment control statements.</summary>
public sealed class SqlAttachmentGrammarTests
{
    /// <summary>Parses attachment paths, modes, whitespace, comments, and escaped quotes.</summary>
    /// <param name="sql">Attachment statement.</param>
    /// <param name="alias">Expected alias.</param>
    /// <param name="path">Expected decoded path.</param>
    /// <param name="readOnly">Expected access mode.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ATTACH ':memory:' AS scratch", "scratch", ":memory:", false)]
    [Arguments("attach 'warehouse.dbrx' as warehouse (read_only);", "warehouse", "warehouse.dbrx", true)]
    [Arguments("ATTACH 'warehouse.dbrx' AS Warehouse (READ_WRITE)", "Warehouse", "warehouse.dbrx", false)]
    [Arguments("/* leading */ ATTACH /* path */ 'it''s.dbrx' -- alias follows\n AS _db2 /* mode */ ( READ_ONLY ) ; -- done", "_db2", "it's.dbrx", true)]
    public async Task Parse_Attach_ReturnsCommand(string sql, string alias, string path, bool readOnly)
    {
        var result = SqlAttachmentCommand.Parse(sql);
        await Assert.That(result.HasValue).IsTrue();
        await Assert.That(result!.Value.Alias).IsEqualTo(alias);
        await Assert.That(result.Value.Path).IsEqualTo(path);
        await Assert.That(result.Value.ReadOnly).IsEqualTo(readOnly);
    }

    /// <summary>Represents a detach command with no path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Parse_Detach_ReturnsCommandWithoutPath()
    {
        var result = SqlAttachmentCommand.Parse("/* leading */ dEtAcH -- alias\n warehouse_2; /* end */");
        await Assert.That(result.HasValue).IsTrue();
        await Assert.That(result!.Value.Alias).IsEqualTo("warehouse_2");
        await Assert.That(result.Value.Path).IsNull();
    }

    /// <summary>Leaves unrelated statements for the normal SQL parser.</summary>
    /// <param name="sql">Unrelated statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'ATTACH x'")]
    [Arguments("/* ATTACH */ SELECT 1")]
    [Arguments("ATTACHMENT")]
    [Arguments("DETACHED")]
    public async Task Parse_UnrelatedStatement_ReturnsNull(string sql) =>
        await Assert.That(SqlAttachmentCommand.Parse(sql)).IsNull();

    /// <summary>Rejects incomplete and extra syntax without disclosing the supplied path.</summary>
    /// <param name="sql">Malformed control statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ATTACH 'secret-path.dbrx'")]
    [Arguments("ATTACH 'secret-path.dbrx' scratch")]
    [Arguments("ATTACH 'secret-path.dbrx' AS scratch (UNKNOWN)")]
    [Arguments("ATTACH 'secret-path.dbrx' AS scratch (READ_ONLY")]
    [Arguments("ATTACH 'secret-path.dbrx' AS scratch; SELECT 1")]
    [Arguments("ATTACH 'secret-path.dbrx AS scratch")]
    [Arguments("DETACH")]
    [Arguments("DETACH scratch extra")]
    public async Task Parse_MalformedControl_ThrowsFormatException(string sql)
    {
        var error = await Assert.That(() => SqlAttachmentCommand.Parse(sql)).Throws<FormatException>();
        await Assert.That(error!.Message.Contains("secret-path.dbrx", StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>Rejects aliases that are reserved or are not simple identifiers.</summary>
    /// <param name="alias">Invalid alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("1warehouse")]
    [Arguments("has-dash")]
    [Arguments("has space")]
    [Arguments("main")]
    [Arguments("TEMP")]
    [Arguments("ReactiveDB")]
    [Arguments("information_schema")]
    [Arguments("PG_CATALOG")]
    public async Task ValidateAlias_InvalidAlias_ThrowsArgumentException(string alias) =>
        await Assert.That(() => SqlAttachmentCommand.ValidateAlias(alias)).Throws<ArgumentException>();

    /// <summary>Accepts simple identifiers with underscores and digits after the first character.</summary>
    /// <param name="alias">Valid alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("warehouse")]
    [Arguments("_db2")]
    [Arguments("A1")]
    public async Task ValidateAlias_ValidAlias_DoesNotThrow(string alias)
    {
        SqlAttachmentCommand.ValidateAlias(alias);
        await Assert.That(SqlAttachmentCommand.Parse($"DETACH {alias}")!.Value.Alias).IsEqualTo(alias);
    }
}
