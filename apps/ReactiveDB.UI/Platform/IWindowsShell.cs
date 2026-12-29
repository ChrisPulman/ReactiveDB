// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Accesses string values beneath HKEY_CURRENT_USER and notifies Explorer of changes.</summary>
internal interface IWindowsShell
{
    /// <summary>Reads a value.</summary>
    /// <param name="key">The key path.</param>
    /// <param name="name">The value name; empty for the default value.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    string? Read(string key, string name);

    /// <summary>Lists the names of the values of a key.</summary>
    /// <param name="key">The key path.</param>
    /// <returns>The names, or nothing when the key does not exist.</returns>
    string[] ReadNames(string key);

    /// <summary>Writes a value, creating its key.</summary>
    /// <param name="key">The key path.</param>
    /// <param name="name">The value name; empty for the default value.</param>
    /// <param name="value">The value.</param>
    void Write(string key, string name, string value);

    /// <summary>Deletes a value if it exists.</summary>
    /// <param name="key">The key path.</param>
    /// <param name="name">The value name; empty for the default value.</param>
    void DeleteValue(string key, string name);

    /// <summary>Deletes a key and everything beneath it if it exists.</summary>
    /// <param name="key">The key path.</param>
    void DeleteTree(string key);

    /// <summary>Deletes a key if it has no values or subkeys.</summary>
    /// <param name="key">The key path.</param>
    void DeleteIfEmpty(string key);

    /// <summary>Tells Explorer to reload file associations.</summary>
    void NotifyChanged();
}
