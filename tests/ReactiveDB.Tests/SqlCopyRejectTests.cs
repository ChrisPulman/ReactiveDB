// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies explicit COPY rejection and accepted-row atomicity.</summary>
public sealed class SqlCopyRejectTests
{
    /// <summary>Header-inclusive first invalid row.</summary>
    private const long FirstRejected = 3;

    /// <summary>Input file.</summary>
    private const string Input = "in.csv";

    /// <summary>Table definition.</summary>
    private const string CreateTable = "CREATE TABLE t (id INTEGER)";

    /// <summary>Accepted rows.</summary>
    private const long Accepted = 2;

    /// <summary>Rows selected in key order.</summary>
    private const string OrderedIds = "SELECT id FROM t ORDER BY id";

    /// <summary>First accepted row.</summary>
    private const string FirstRow = "id=Int32:1;";

    /// <summary>Copy that retains recoverable errors.</summary>
    private const string CopyRecovering = "COPY t FROM 'in.csv' (IGNORE_ERRORS, STORE_REJECTS)";

    /// <summary>Row published by the competing writer.</summary>
    private const string WinningRow = "id=Int32:10;";

    /// <summary>Rejected input file.</summary>
    private const string RejectedInput = "file=String:in.csv;";

    /// <summary>JSON shape and scalar conversion errors omit only their complete records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsJsonConversionFailures()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("in.jsonl"), "{\"id\":1}\n{\"id\":\"bad\"}\n{\"id\":[]}\n0\n{\"id\":2}\n");
        _ = await root.ExecuteAsync(CreateTable);
        await Assert.That(await root.ExecuteAsync("COPY t FROM 'in.jsonl' (IGNORE_ERRORS, STORE_REJECTS, REJECTS_LIMIT 2)")).IsEqualTo(Accepted);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, OrderedIds))
            .IsEquivalentTo([FirstRow, "id=Int32:2;"]);
        var diagnostic = root.Database.Current.GetFileDiagnostics()[0];
        await Assert.That(diagnostic.Location).IsEqualTo("$.id");
        await Assert.That(diagnostic.PhysicalLine).IsEqualTo(Accepted);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT error_code FROM reactivedb_rejects()"))
            .IsEquivalentTo(["error_code=String:JSON_CONVERSION;", "error_code=String:JSON_CONVERSION;"]);
    }

    /// <summary>Width and scalar conversion failures can be omitted and inspected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsAndStoresRecoverableRows()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id,flag\n1,true\nbad,true\n2\n3,true,extra\n4,false\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, flag BOOLEAN)");
        await Assert.That(await root.ExecuteAsync(CopyRecovering)).IsEqualTo(Accepted);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, OrderedIds))
            .IsEquivalentTo([FirstRow, "id=Int32:4;"]);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT error_code FROM reactivedb_rejects() ORDER BY record_number"))
            .IsEquivalentTo(["error_code=String:CSV_CONVERSION;", "error_code=String:CSV_TOO_FEW_FIELDS;", "error_code=String:CSV_TOO_MANY_FIELDS;"]);
    }

    /// <summary>The rejection limit bounds stored diagnostics without limiting accepted rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectLimitBoundsRetention()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id\n1\nbad\n2\nbad\n");
        _ = await root.ExecuteAsync(CreateTable);
        await Assert.That(await root.ExecuteAsync("COPY t FROM 'in.csv' (IGNORE_ERRORS, REJECTS_LIMIT 1)")).IsEqualTo(Accepted);
        var diagnostics = root.Database.Current.GetFileDiagnostics();
        await Assert.That(diagnostics.Count).IsEqualTo(1);
        await Assert.That(diagnostics[0]).IsEqualTo(new("CSV_CONVERSION", Input, FirstRejected, FirstRejected, "1"));
        var rejects = await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM reactivedb_rejects()");
        await Assert.That(rejects.Length).IsEqualTo(1);
    }

    /// <summary>Skipping conversion failures does not skip required-column or key violations.</summary>
    /// <param name="declaration">Constrained target.</param>
    /// <param name="records">Accepted parser records that violate a constraint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id INTEGER PRIMARY KEY", "id\n1\nbad\n1\n")]
    [Arguments("id INTEGER NOT NULL", "id\n1\nbad\n\n")]
    public async Task ConstraintsRemainAtomic(string declaration, string records)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), records);
        _ = await root.ExecuteAsync($"CREATE TABLE t ({declaration})");
        var error = await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'in.csv' (IGNORE_ERRORS)"))
            .Throws<InvalidOperationException>();
        var diagnostic = await Assert.That(error!.Data[nameof(FileDiagnostic)]).IsTypeOf<FileDiagnostic>();
        await Assert.That(diagnostic!.Code).IsEqualTo("COPY_CONSTRAINT");
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t")).IsEmpty();
    }

    /// <summary>Default scalar conversion errors carry the file and position.</summary>
    /// <param name="file">Local input.</param>
    /// <param name="content">Bad record.</param>
    /// <param name="code">Expected error code.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("bad.csv", "id\nbad\n", "CSV_CONVERSION")]
    [Arguments("bad.json", "{\"id\":\"bad\"}", "JSON_CONVERSION")]
    [Arguments("shape.json", "{\"id\":[]}", "JSON_CONVERSION")]
    public async Task PreservesInsertFailure(string file, string content, string code)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(file), content);
        _ = await root.ExecuteAsync(CreateTable);
        var error = await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM '{file}'")).Throws<FormatException>();
        var diagnostic = await Assert.That(error!.Data[nameof(FileDiagnostic)]).IsTypeOf<FileDiagnostic>();
        await Assert.That(diagnostic!.Code).IsEqualTo(code);
        await Assert.That(diagnostic.File).IsEqualTo(file);
        await Assert.That(diagnostic.PhysicalLine).IsEqualTo(diagnostic.RecordNumber);
    }

    /// <summary>Recovery can explicitly disable session retention.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisablesRetention()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id\nbad\n1\n");
        _ = await root.ExecuteAsync(CreateTable);
        await Assert.That(await root.ExecuteAsync("COPY t FROM 'in.csv' (IGNORE_ERRORS, STORE_REJECTS false)")).IsEqualTo(1L);
        await Assert.That(root.Database.Current.GetFileDiagnostics()).IsEmpty();
    }

    /// <summary>A replay replaces only the losing attempt's COPY diagnostics and preserves other queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetryRetainsRejectsOnce()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id\nbad\nbad\n1\n");
        await File.WriteAllTextAsync(root.Combine("prior.csv"), "id\nbad\n");
        await File.WriteAllTextAsync(root.Combine("winner.csv"), "id\nbad\n10\n");
        await File.WriteAllTextAsync(root.Combine("empty.csv"), "id\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)");
        _ = await root.ExecuteAsync("COPY t FROM 'prior.csv' (IGNORE_ERRORS, STORE_REJECTS)");
        const int expectedAttempts = 2;
        const int expectedRejects = 4;
        const int expectedScans = 3;
        var attempts = 0;
        _ = await root.Database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                attempts++;
                _ = await transaction.ExecuteSqlAsync(CopyRecovering, token);
                _ = await transaction.ExecuteSqlAsync("COPY t FROM 'empty.csv' (IGNORE_ERRORS, STORE_REJECTS)", token);
                if (attempt.Number == 1)
                {
                    _ = await root.ExecuteAsync("COPY t FROM 'winner.csv' (IGNORE_ERRORS, STORE_REJECTS)");
                }
            },
            new(expectedAttempts, TimeSpan.Zero, TimeSpan.FromMinutes(1)),
            CancellationToken.None);

        await Assert.That(attempts).IsEqualTo(expectedAttempts);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, OrderedIds))
            .IsEquivalentTo([FirstRow, WinningRow]);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT file FROM reactivedb_rejects()"))
            .IsEquivalentTo(["file=String:prior.csv;", "file=String:winner.csv;", RejectedInput, RejectedInput]);
        await Assert.That(root.Database.Current.GetFileDiagnostics().Count).IsEqualTo(expectedRejects);
        await Assert.That((await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM reactivedb_reject_scans()")).Length).IsEqualTo(expectedScans);
    }

    /// <summary>An exhausted conflict keeps the failed attempt's diagnostics available to its caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExhaustedRetryPreservesRejects()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id\nbad\n1\n");
        _ = await root.ExecuteAsync(CreateTable);
        await Assert.That(async () => await root.Database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                _ = await transaction.ExecuteSqlAsync(CopyRecovering, token);
                _ = await root.ExecuteAsync("INSERT INTO t VALUES (10)");
            },
            new(1, TimeSpan.Zero, TimeSpan.FromMinutes(1)),
            CancellationToken.None)).Throws<DatabaseWriteConflictException>();
        await Assert.That(root.Database.Current.GetFileDiagnostics().Count).IsEqualTo(1);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t"))
            .IsEquivalentTo([WinningRow]);
    }

    /// <summary>A COPY retry also handles a retained query whose input has no rejected rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetryWithoutRejectedRows()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id\n1\n");
        _ = await root.ExecuteAsync(CreateTable);
        const int expectedAttempts = 2;
        _ = await root.Database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                _ = await transaction.ExecuteSqlAsync(CopyRecovering, token);
                if (attempt.Number == 1)
                {
                    _ = await root.ExecuteAsync("INSERT INTO t VALUES (10)");
                }
            },
            new(expectedAttempts, TimeSpan.Zero, TimeSpan.FromMinutes(1)),
            CancellationToken.None);
        await Assert.That(root.Database.Current.GetFileDiagnostics()).IsEmpty();
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, OrderedIds))
            .IsEquivalentTo([FirstRow, WinningRow]);
    }

    /// <summary>Reject options are validated before the input is read.</summary>
    /// <param name="option">Invalid option.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("IGNORE_ERRORS invalid")]
    [Arguments("STORE_REJECTS invalid")]
    [Arguments("STORE_REJECTS true")]
    [Arguments("REJECTS_LIMIT -1")]
    public async Task RejectsInvalidOptions(string option)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id\n1\n");
        _ = await root.ExecuteAsync(CreateTable);
        await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM 'in.csv' ({option})"))
            .Throws<FormatException>();
    }
}
