// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies partitioned and append COPY option grammar before output begins.</summary>
public sealed class SqlCopyDirectoryGrammarTests
{
    /// <summary>Directory modes infer CSV and retain ordered decoded identifiers.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ParsesQuotedPartitions()
    {
        const string sql = "COPY t TO 'output' (PARTITION_BY (year, \"a,b\", \"a\"\"b\", \"(region)\"), APPEND true)";
        var groups = SqlTransfer.Parse(sql);
        var options = SqlTransferOptions.Parse(groups["options"].Value, SqlTransfer.PathOf(groups), SqlTransferOptions.CopyTo);

        await Assert.That(SqlTransfer.IsReadOnly(sql)).IsTrue();
        await Assert.That(options.Format).IsEqualTo(SqlTransferFormat.Csv);
        await Assert.That(options.PartitionBy).IsEquivalentTo(["year", "a,b", "a\"b", "(region)"]);
        await Assert.That(options.PartitionBy[0]).IsEqualTo("year");
        await Assert.That(options.PartitionBy[3]).IsEqualTo("(region)");
        await Assert.That(options.Append).IsTrue();
        await Assert.That(options.Overwrite).IsFalse();
    }

    /// <summary>Explicit booleans and format inference preserve ordinary COPY behavior.</summary>
    /// <param name="text">Options.</param>
    /// <param name="path">Destination.</param>
    /// <param name="format">Expected format.</param>
    /// <param name="append">Expected append setting.</param>
    /// <param name="overwrite">Expected overwrite setting.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("APPEND", "directory", "Csv", true, false)]
    [Arguments("APPEND false, OVERWRITE true", "file.csv", "Csv", false, true)]
    [Arguments("APPEND true, OVERWRITE false", "file.json", "Json", true, false)]
    [Arguments("APPEND false, OVERWRITE false", "file.parquet", "Parquet", false, false)]
    [Arguments("FORMAT json, APPEND true", "directory", "Json", true, false)]
    [Arguments("", "file.csv", "Csv", false, false)]
    public async Task ParsesModeFlags(string text, string path, string format, bool append, bool overwrite)
    {
        var options = SqlTransferOptions.Parse(text, path, SqlTransferOptions.CopyTo);
        await Assert.That(options.Format.ToString()).IsEqualTo(format);
        await Assert.That(options.Append).IsEqualTo(append);
        await Assert.That(options.Overwrite).IsEqualTo(overwrite);
        await Assert.That(options.PartitionBy).IsEmpty();
        await Assert.That(SqlTransferOptions.For(options.Format).PartitionBy).IsEmpty();
    }

    /// <summary>Partitioning by itself enables extensionless output directories.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ParsesPartitionWithoutAppend()
    {
        var options = SqlTransferOptions.Parse("PARTITION_BY (first, second)", "directory", SqlTransferOptions.CopyTo);
        await Assert.That(options.PartitionBy).IsEquivalentTo(["first", "second"]);
        await Assert.That(options.Format).IsEqualTo(SqlTransferFormat.Csv);
        await Assert.That(options.Append).IsFalse();
    }

    /// <summary>Malformed identifiers, repeated names, conflicting flags and unsupported modes fail.</summary>
    /// <param name="text">Invalid options.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("PARTITION_BY")]
    [Arguments("PARTITION_BY col")]
    [Arguments("PARTITION_BY '(a)'")]
    [Arguments("PARTITION_BY ()")]
    [Arguments("PARTITION_BY ( )")]
    [Arguments("PARTITION_BY (a,)")]
    [Arguments("PARTITION_BY (,a)")]
    [Arguments("PARTITION_BY (a b)")]
    [Arguments("PARTITION_BY ('a')")]
    [Arguments("PARTITION_BY (1)")]
    [Arguments("PARTITION_BY (\"\")")]
    [Arguments("PARTITION_BY (a, A)")]
    [Arguments("PARTITION_BY (a, \"a\")")]
    [Arguments("PARTITION_BY (a), PARTITION_BY (b)")]
    [Arguments("PARTITION_BY ((a))")]
    [Arguments("PARTITION_BY (a")]
    [Arguments("PARTITION_BY (\"a)")]
    [Arguments("APPEND true, OVERWRITE true")]
    [Arguments("APPEND false, APPEND true")]
    [Arguments("APPEND invalid")]
    [Arguments("OVERWRITE invalid")]
    public async Task RejectsInvalidOptions(string text) =>
        await Assert.That(() => SqlTransferOptions.Parse(text, "file.csv", SqlTransferOptions.CopyTo)).Throws<FormatException>();

    /// <summary>Directory modes cannot be used by input or database export.</summary>
    /// <param name="text">Output-only option.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("APPEND true")]
    [Arguments("PARTITION_BY (a)")]
    public async Task RejectsModesOutsideCopyTo(string text)
    {
        await Assert.That(() => SqlTransferOptions.Parse(text, "file.csv", SqlTransferOptions.CopyFrom)).Throws<FormatException>();
        await Assert.That(() => SqlTransferOptions.Parse(text, null, SqlTransferOptions.Export)).Throws<FormatException>();
    }

    /// <summary>Ordinary extensionless destinations continue to require an explicit format.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsExtensionlessOrdinaryOutput() =>
        await Assert.That(static () => SqlTransferOptions.Parse("APPEND false", "directory", SqlTransferOptions.CopyTo)).Throws<FormatException>();

    /// <summary>The statement grammar rejects malformed nested lists.</summary>
    /// <param name="sql">Malformed statement.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("COPY t TO 'out' (PARTITION_BY ((a)))")]
    [Arguments("COPY t TO 'out' (PARTITION_BY (a)")]
    [Arguments("COPY t TO 'out' (PARTITION_BY (\"a))")]
    public async Task RejectsMalformedStatements(string sql)
    {
        await Assert.That(() => SqlTransfer.Parse(sql)).Throws<FormatException>();
        await Assert.That(SqlTransfer.IsReadOnly(sql)).IsFalse();
    }
}
