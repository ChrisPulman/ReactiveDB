// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Character encodings of text files.</summary>
internal enum TextEncoding
{
    /// <summary>UTF-8, which queries read in place.</summary>
    Utf8 = 0,

    /// <summary>UTF-16, as written by spreadsheet programs under the name Unicode text.</summary>
    Utf16 = 1,

    /// <summary>Western European Windows text (code page 1252).</summary>
    Windows = 2,
}
