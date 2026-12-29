// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace ReactiveDB.UI.Platform;

/// <summary>Accesses the current user's registry and Explorer.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsShell : IWindowsShell
{
    /// <summary>The SHCNE_ASSOCCHANGED event.</summary>
    private const int AssociationsChanged = 0x08000000;

    /// <summary>SHCNF_IDLIST, required with SHCNE_ASSOCCHANGED.</summary>
    private const uint ItemIdentifiers = 0;

    /// <inheritdoc/>
    public string? Read(string key, string name)
    {
        using var opened = Registry.CurrentUser.OpenSubKey(key);
        return opened?.GetValue(name) as string;
    }

    /// <inheritdoc/>
    public string[] ReadNames(string key)
    {
        using var opened = Registry.CurrentUser.OpenSubKey(key);
        return opened?.GetValueNames() ?? [];
    }

    /// <inheritdoc/>
    public void Write(string key, string name, string value)
    {
        using var opened = Registry.CurrentUser.CreateSubKey(key);
        opened.SetValue(name, value, RegistryValueKind.String);
    }

    /// <inheritdoc/>
    public void DeleteValue(string key, string name)
    {
        using var opened = Registry.CurrentUser.OpenSubKey(key, writable: true);
        opened?.DeleteValue(name, throwOnMissingValue: false);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DeleteTree(string key) => Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);

    /// <inheritdoc/>
    public void DeleteIfEmpty(string key)
    {
        using (var opened = Registry.CurrentUser.OpenSubKey(key))
        {
            if (opened is not { ValueCount: 0, SubKeyCount: 0 })
            {
                return;
            }
        }

        Registry.CurrentUser.DeleteSubKey(key, throwOnMissingSubKey: false);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void NotifyChanged() => NativeMethods.NotifyShell(AssociationsChanged, ItemIdentifiers, 0, 0);
}
