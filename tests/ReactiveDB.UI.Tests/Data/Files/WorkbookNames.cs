// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Gives names to cells of a workbook.</summary>
internal static class WorkbookNames
{
    /// <summary>End of the worksheets in the description of a workbook, which the names follow.</summary>
    private const string End = "</sheets>";

    /// <summary>Adds names to a workbook.</summary>
    /// <param name="path">Workbook path.</param>
    /// <param name="names">The definedName elements.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task AddAsync(string path, string names)
    {
        await using var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Update);
        var entry = archive.GetEntry("xl/workbook.xml")!;
        string text;
        using (var reader = new StreamReader(await entry.OpenAsync()))
        {
            text = await reader.ReadToEndAsync();
        }

        await using var output = await entry.OpenAsync();
        output.SetLength(0);
        await using var writer = new StreamWriter(output);
        await writer.WriteAsync(text.Insert(text.IndexOf(End, StringComparison.Ordinal) + End.Length, $"<definedNames>{names}</definedNames>"));
    }
}
