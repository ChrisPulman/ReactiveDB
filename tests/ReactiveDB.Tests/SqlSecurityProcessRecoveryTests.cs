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
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("grant", false)]
    [Arguments("grant", true)]
    [Arguments("revoke", false)]
    [Arguments("revoke", true)]
    [Arguments("drop", false)]
    [Arguments("drop", true)]
    public async Task ProcessKillPreservesAtomicSecurity(string operation, bool committed)
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-security-kill-");
        try
        {
            var path = Path.Combine(directory.FullName, "security.dbrx");
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.RecoveryProbe.dll"));
            start.ArgumentList.Add(path);
            start.ArgumentList.Add("security");
            start.ArgumentList.Add(operation);
            start.ArgumentList.Add(committed ? "committed" : "staged");
            using (var process = Process.Start(start)!)
            {
                try
                {
                    await Assert.That(await process.StandardOutput.ReadLineAsync(deadline.Token)).IsEqualTo(committed ? "acknowledged" : "staged");
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }

                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(1));
                }
            }

            await WaitForLeaseAsync(path, deadline.Token);

            // Reopen twice: replay must remain stable after the first recovered handle closes.
            for (var reopen = 0; reopen < ReopenCount; reopen++)
            {
                await using var recovered = await DatabaseFile.OpenAsync(path, new(), deadline.Token);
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
