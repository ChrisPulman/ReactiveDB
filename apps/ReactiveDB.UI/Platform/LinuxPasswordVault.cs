// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Keeps passwords in the secret service of a Linux desktop, such as the GNOME keyring or KWallet.</summary>
/// <param name="tool">Full path of <c>secret-tool</c>.</param>
internal sealed class LinuxPasswordVault(string tool) : IPasswordVault
{
    /// <summary>Attribute that selects the entries of this application.</summary>
    private const string Service = "service";

    /// <summary>Name of this application.</summary>
    private const string Application = "ReactiveDB";

    /// <summary>Attribute that selects a connection.</summary>
    private const string Account = "connection";

    /// <inheritdoc/>
    public string Name => "the keyring of your desktop";

    /// <inheritdoc/>
    public async Task<bool> SaveAsync(string account, string password, CancellationToken cancellationToken) =>
        await PasswordTool.RunAsync(tool, ["store", $"--label=ReactiveDB: {account}", Service, Application, Account, account], password, cancellationToken).ConfigureAwait(false) is not null;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<string?> ReadAsync(string account, CancellationToken cancellationToken) =>
        PasswordTool.RunAsync(tool, ["lookup", Service, Application, Account, account], string.Empty, cancellationToken);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemoveAsync(string account, CancellationToken cancellationToken) =>
        PasswordTool.RunAsync(tool, ["clear", Service, Application, Account, account], string.Empty, cancellationToken);
}
