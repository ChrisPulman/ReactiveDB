// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Text formats for copied cells.</summary>
internal enum CopyStyle
{
    /// <summary>Values separated by tabs, which spreadsheets accept.</summary>
    Plain = 0,

    /// <summary>Values separated by tabs below the column names.</summary>
    Headers = 1,

    /// <summary>INSERT statements.</summary>
    Insert = 2,

    /// <summary>A JSON array of objects.</summary>
    Json = 3,

    /// <summary>A Markdown table.</summary>
    Markdown = 4,
}
