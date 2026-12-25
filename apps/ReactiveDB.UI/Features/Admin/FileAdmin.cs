// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Overview of a data file or a folder of data files.</summary>
internal static class FileAdmin
{
    /// <summary>Creates the overview.</summary>
    /// <param name="session">File or folder.</param>
    /// <returns>Overview and commands.</returns>
    internal static AdminProfile Create(FileSession session) => new(
        [new("Files", _ => Task.FromResult(new OverviewContent { Table = Read(session.Location), Empty = "This folder has no files." })) { IsWide = true }],
        new Dictionary<string, IReadOnlyList<AdminReport>>(),
        [CommandNames.CopyReport]);

    /// <summary>Lists files with their size, format and time.</summary>
    /// <param name="path">File or folder.</param>
    /// <returns>Files, the largest first.</returns>
    internal static AdminTable Read(string path)
    {
        var files = File.Exists(path) ? [new FileInfo(path)] : new DirectoryInfo(path).GetFiles();
        Array.Sort(files, static (left, right) => right.Length.CompareTo(left.Length));
        return new(
            [new(AdminNames.Name), new(AdminNames.Size, AdminFormat.Size), new("Format"), new(AdminNames.Saved, AdminFormat.Time)],
            Array.ConvertAll(files, static file => (object?[])[file.Name, file.Length, FormatOf(file), file.LastWriteTimeUtc]));
    }

    /// <summary>Names the format of a file.</summary>
    /// <param name="file">File.</param>
    /// <returns>The extension in capital letters.</returns>
    private static string FormatOf(FileInfo file) => file.Extension.Length > 1 ? file.Extension[1..].ToUpperInvariant() : "Unknown";
}
