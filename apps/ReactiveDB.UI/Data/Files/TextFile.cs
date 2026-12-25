// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>A text file, or a group of text files read as one table, with the options that apply to it.</summary>
/// <param name="Argument">Path, pattern or list of paths relative to the opened directory, as SQL.</param>
/// <param name="File">Full path of the file, or of the first file of a group.</param>
/// <param name="Grouping">Further arguments for a group of files, or empty text.</param>
/// <param name="Detected">Options found in the file.</param>
/// <param name="Options">Options in use.</param>
internal sealed record TextFile(string Argument, string File, string Grouping, TextOptions Detected, TextOptions Options)
{
    /// <summary>Gets a value indicating whether the lines have several fields. Other text is only listed when it is opened by itself.</summary>
    internal bool IsTable { get; init; } = true;

    /// <summary>Gets a value indicating whether the options were detected. Otherwise every query detects them.</summary>
    internal bool IsExamined { get; init; } = true;

    /// <summary>Gets a value indicating whether queries read the file in place. Other files are decoded by the application.</summary>
    internal bool IsReadInPlace => Options.Encoding is TextEncoding.Utf8 && FileCompression.IsReadInPlace(File);

    /// <summary>Gets the SQL that reads the file in place.</summary>
    internal string Source => $"read_csv_auto({Argument}{Options.Arguments(Detected)}{Grouping})";
}
