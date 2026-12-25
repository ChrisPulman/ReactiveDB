// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Web;

/// <summary>Recognizes files that can be opened after a download.</summary>
internal static class WebFormats
{
    /// <summary>Reports whether a file is a database, which other programs can have open.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Whether it is a ReactiveDB or SQLite database.</returns>
    internal static bool IsDatabase(string name)
    {
        var extension = Path.GetExtension(name);
        return extension.Equals(SourceFactory.DatabaseExtension, StringComparison.OrdinalIgnoreCase) || SourceFactory.SqliteExtensions.Contains(extension);
    }

    /// <summary>Reports whether a file can be opened.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Whether its ending names a database or a format of data files.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool CanOpen(string name) => IsDatabase(name) || FileFormats.IsSupported(name);
}
