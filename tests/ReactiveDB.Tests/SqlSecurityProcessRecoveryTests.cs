// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.Tests;

/// <summary>Checks atomic security recovery across real process termination.</summary>
public sealed class SqlSecurityProcessRecoveryTests
{
    /// <summary>Principal whose grants are changed in the child transaction.</summary>
    private const string Reader = "reader";

    /// <summary>Verifies both the initial recovery and a subsequent recovery.</summary>
    private const int ReopenCount = 2;

    /// <summary>Recovers all acknowledged privileges and data, or none of a staged transaction.</summary>
    /// <param name="operation">Security statement family.</param>
    /// <param name="committed">Whether the child acknowledges commit before termination.</param>
    /// <param name="encrypted">Whether the child uses encrypted storage.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("grant", false, false)]
    [Arguments("grant", false, true)]
    [Arguments("grant", true, false)]
    [Arguments("grant", true, true)]
    [Arguments("revoke", false, false)]
    [Arguments("revoke", false, true)]
    [Arguments("revoke", true, false)]
    [Arguments("revoke", true, true)]
    [Arguments("drop", false, false)]
    [Arguments("drop", false, true)]
    [Arguments("drop", true, false)]
    [Arguments("drop", true, true)]
    public async Task ProcessKillPreservesAtomicSecurity(string operation, bool committed, bool encrypted)
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-security-kill-");
        try
        {
            var path = Path.Combine(directory.FullName, "security.dbrx");
            const byte encryptionSeed = 9;
            using var ring = encrypted
                ? new DatabaseKeyRing("security-probe", System.Security.Cryptography.SHA256.HashData([encryptionSeed]))
                : null;
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            await KillProbeAsync(path, operation, committed, encrypted, deadline.Token);
            await WaitForLeaseAsync(path, deadline.Token);

            // Reopen twice: replay must remain stable after the first recovered handle closes.
            for (var reopen = 0; reopen < ReopenCount; reopen++)
            {
                await using var recovered = await DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { KeyProvider = ring }, deadline.Token);
                var security = recovered.Current.Definitions.Security;
                var allowed = operation == "grant" ? committed : !committed;
                await Assert.That(security.Allows(Reader, SqlSecurityObjectKind.Database, "reactivedb", SqlPrivilege.Connect)).IsEqualTo(allowed);
                await Assert.That(security.Allows(Reader, SqlSecurityObjectKind.Schema, "main", SqlPrivilege.Usage)).IsEqualTo(allowed);
                await Assert.That(security.Allows(Reader, SqlSecurityObjectKind.Table, "entries", SqlPrivilege.Select)).IsEqualTo(allowed);
                await Assert.That(security.IsEmpty).IsEqualTo(operation == "drop" && committed);
                var rows = await recovered.Current.QuerySql("SELECT id FROM entries", deadline.Token).ToArrayAsync();
                await Assert.That(rows.Length).IsEqualTo(committed ? 1 : 0);
                if (committed)
                {
                    await Assert.That(rows[0]["id"]).IsEqualTo(1);
                }
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Terminates the child at the requested transaction boundary.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="operation">Security statement family.</param>
    /// <param name="committed">Whether to wait for commit acknowledgement.</param>
    /// <param name="encrypted">Whether to open encrypted storage.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Child termination.</returns>
    private static async Task KillProbeAsync(string path, string operation, bool committed, bool encrypted, CancellationToken token)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
        start.ArgumentList.Add(path);
        start.ArgumentList.Add("security");
        start.ArgumentList.Add(operation);
        start.ArgumentList.Add(committed ? "committed" : "staged");
        if (encrypted)
        {
            start.ArgumentList.Add("encrypted");
        }

        using var process = Process.Start(start)!;
        try
        {
            await Assert.That(await process.StandardOutput.ReadLineAsync(token)).IsEqualTo(committed ? "acknowledged" : "staged");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }

            using var shutdown = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            await process.WaitForExitAsync(shutdown.Token);
        }
    }

    /// <summary>Waits for operating-system release of the killed child's database lease.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Lease release completion.</returns>
    private static async Task WaitForLeaseAsync(string path, CancellationToken token)
    {
        const int pollMilliseconds = 20;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var lease = File.OpenHandle($"{path}.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return;
            }
            catch (IOException)
            {
                await Task.Delay(pollMilliseconds, token);
            }
        }
    }
}
