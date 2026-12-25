// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Platform;

/// <summary>Keeps passwords in the login keychain of macOS.</summary>
/// <param name="tool">Full path of <c>security</c>.</param>
internal sealed class MacPasswordVault(string tool) : IPasswordVault
{
    /// <summary>Name of the entries of this application.</summary>
    private const string Service = "ReactiveDB";

    /// <summary>Option that names the service.</summary>
    private const string ServiceOption = "-s";

    /// <summary>Option that names the account.</summary>
    private const string AccountOption = "-a";

    /// <inheritdoc/>
    public string Name => "your macOS keychain";

    /// <inheritdoc/>
    public async Task<bool> SaveAsync(string account, string password, CancellationToken cancellationToken)
    {
        // The interactive mode reads the command from a pipe, and hexadecimal text needs no quotes.
        var command = $"add-generic-password -U {AccountOption} \"{Quote(account)}\" {ServiceOption} {Service} -X {Convert.ToHexString(Encoding.UTF8.GetBytes(password))}\n";
        _ = await PasswordTool.RunAsync(tool, ["-i"], command, cancellationToken).ConfigureAwait(false);

        // The interactive mode does not report whether the command succeeded.
        return await ReadAsync(account, cancellationToken).ConfigureAwait(false) == password;
    }

    /// <inheritdoc/>
    public async Task<string?> ReadAsync(string account, CancellationToken cancellationToken) =>
        (await PasswordTool.RunAsync(tool, ["find-generic-password", AccountOption, account, ServiceOption, Service, "-w"], string.Empty, cancellationToken).ConfigureAwait(false))?.TrimEnd('\n');

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemoveAsync(string account, CancellationToken cancellationToken) =>
        PasswordTool.RunAsync(tool, ["delete-generic-password", AccountOption, account, ServiceOption, Service], string.Empty, cancellationToken);

    /// <summary>Protects the special characters of a quoted argument.</summary>
    /// <param name="text">Argument.</param>
    /// <returns>The argument without line breaks, in which quotes and backslashes are escaped.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Quote(string text) => text.ReplaceLineEndings(" ").Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}
