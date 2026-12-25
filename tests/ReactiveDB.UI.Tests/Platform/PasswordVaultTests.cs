// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Tests.Platform;

/// <summary>Tests the password store of a Linux desktop with a tool that behaves like <c>secret-tool</c>.</summary>
public sealed class PasswordVaultTests
{
    /// <summary>Saved connection.</summary>
    private const string Account = "Work & home";

    /// <summary>Stores a password beside itself and records how it was called.</summary>
    private const string Tool = """
        #!/bin/sh
        folder=$(dirname "$0")
        echo "$@" >> "$folder/calls"
        case "$1" in
          store) cat > "$folder/value" ;;
          lookup) cat "$folder/value" 2>/dev/null || exit 1 ;;
          clear) rm "$folder/value" ;;
        esac
        """;

    /// <summary>Works like the tool of macOS: it reads the command from a pipe, and prints a password that is not plain ASCII as hexadecimal digits.</summary>
    private const string MacTool = """
        #!/usr/bin/env bash
        folder=$(dirname "$0")
        echo "$@" >> "$folder/calls"
        case "$1" in
          -i) sed 's/.* -X //' > "$folder/value" ;;
          find-generic-password)
            [ -f "$folder/value" ] || exit 44
            text=$(printf '%b' "$(sed 's/../\\x&/g' "$folder/value")")
            if printf '%s' "$text" | LC_ALL=C grep -q '[^ -~]'; then tr 'A-F' 'a-f' < "$folder/value"; else printf '%s\n' "$text"; fi ;;
          delete-generic-password) rm "$folder/value" ;;
        esac
        """;

    /// <summary>The keychain of macOS returns every password as it was stored, also one with letters outside of ASCII.</summary>
    /// <param name="secret">Password.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("it's \"plain\" \\ $HOME")]
    [Arguments("c3a9")]
    [Arguments("Müller €")]
    [Arguments("utf-8;base64,abcd")]
    public async Task KeychainKeepsEveryPassword(string secret)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var path = directory.File("security");
        await File.WriteAllTextAsync(path, MacTool);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var vault = new MacPasswordVault(path);
        await Assert.That(await vault.ReadAsync(Account, CancellationToken.None)).IsNull();
        await Assert.That(await vault.SaveAsync(Account, secret, CancellationToken.None)).IsTrue();
        await Assert.That(await vault.ReadAsync(Account, CancellationToken.None)).IsEqualTo(secret);
        await vault.RemoveAsync(Account, CancellationToken.None);
        await Assert.That(await vault.ReadAsync(Account, CancellationToken.None)).IsNull();
        await Assert.That(await File.ReadAllTextAsync(directory.File("calls"))).DoesNotContain(secret);
    }

    /// <summary>A password returns as it was stored, never appears among the arguments of a process and can be removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PasswordsPassThroughPipes()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var secret = $"it's {Guid.NewGuid():N} €";
        using var directory = new TemporaryDirectory();
        var path = directory.File("secret-tool");
        await File.WriteAllTextAsync(path, Tool);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await Assert.That(PasswordVault.FindTool($"relative:{directory.File("missing")}:{directory.Path}")).IsEqualTo(path);
        var vault = new LinuxPasswordVault(path);
        await Assert.That(await vault.ReadAsync(Account, CancellationToken.None)).IsNull();
        await Assert.That(await vault.SaveAsync(Account, secret, CancellationToken.None)).IsTrue();
        await Assert.That(await vault.ReadAsync(Account, CancellationToken.None)).IsEqualTo(secret);
        await vault.RemoveAsync(Account, CancellationToken.None);
        await Assert.That(await vault.ReadAsync(Account, CancellationToken.None)).IsNull();
        var calls = await File.ReadAllTextAsync(directory.File("calls"));
        await Assert.That(calls).Contains(Account);
        await Assert.That(calls).DoesNotContain(secret);
    }

    /// <summary>A tool that is missing or fails means that nothing is stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingToolStoresNothing()
    {
        var vault = new LinuxPasswordVault("/missing/secret-tool");
        await Assert.That(await vault.SaveAsync(Account, Account, CancellationToken.None)).IsFalse();
        await Assert.That(PasswordVault.FindTool(null)).IsNull();
    }
}
