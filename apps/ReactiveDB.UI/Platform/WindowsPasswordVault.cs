// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace ReactiveDB.UI.Platform;

/// <summary>Keeps passwords in the Credential Manager of Windows.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsPasswordVault : IPasswordVault
{
    /// <summary>Type of a credential that Windows does not use itself.</summary>
    private const uint Generic = 1;

    /// <summary>Keeps the credential for this user of this computer.</summary>
    private const uint LocalMachine = 2;

    /// <summary>Bits of the first half of a word that holds two values.</summary>
    private const int HalfWord = 32;

    /// <summary>Word of the reserved flags and the type.</summary>
    private const int TypeWord = 0;

    /// <summary>Word of the address of the name.</summary>
    private const int TargetWord = 1;

    /// <summary>Word of the length of the secret in bytes.</summary>
    private const int SizeWord = 4;

    /// <summary>Word of the address of the secret.</summary>
    private const int SecretWord = 5;

    /// <summary>Word that tells how long the credential is kept.</summary>
    private const int PersistWord = 6;

    /// <summary>Word of the address of the user name, which is the last one.</summary>
    private const int UserWord = 9;

    /// <inheritdoc/>
    public string Name => "the Windows Credential Manager";

    /// <inheritdoc/>
    public Task<bool> SaveAsync(string account, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bytes = Encoding.Unicode.GetBytes(password);
        var secret = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        var target = Marshal.StringToHGlobalUni(TargetOf(account));
        var user = Marshal.StringToHGlobalUni(account);
        try
        {
            var credential = new long[UserWord + 1];
            credential[TypeWord] = (long)Generic << HalfWord;
            credential[TargetWord] = target;
            credential[SizeWord] = bytes.Length;
            credential[SecretWord] = secret.AddrOfPinnedObject();
            credential[PersistWord] = LocalMachine;
            credential[UserWord] = user;
            return Task.FromResult(NativeMethods.WriteCredential(credential, 0));
        }
        finally
        {
            Array.Clear(bytes);
            secret.Free();
            Marshal.FreeHGlobal(target);
            Marshal.FreeHGlobal(user);
        }
    }

    /// <inheritdoc/>
    public Task<string?> ReadAsync(string account, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!NativeMethods.ReadCredential(TargetOf(account), Generic, 0, out var address))
        {
            return Task.FromResult<string?>(null);
        }

        try
        {
            var secret = Marshal.ReadIntPtr(address, SecretWord * sizeof(long));
            var length = Marshal.ReadInt32(address, SizeWord * sizeof(long)) / sizeof(char);
            return Task.FromResult(secret == 0 ? null : Marshal.PtrToStringUni(secret, length));
        }
        finally
        {
            NativeMethods.FreeCredential(address);
        }
    }

    /// <inheritdoc/>
    public Task RemoveAsync(string account, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = NativeMethods.DeleteCredential(TargetOf(account), Generic, 0);
        return Task.CompletedTask;
    }

    /// <summary>Names the credential of a connection.</summary>
    /// <param name="account">Name of the connection.</param>
    /// <returns>The name shown in the Credential Manager.</returns>
    private static string TargetOf(string account) => $"ReactiveDB:{account}";
}
