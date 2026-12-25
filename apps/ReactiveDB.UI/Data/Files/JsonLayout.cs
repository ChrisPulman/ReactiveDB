// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>How the objects of a JSON file become rows.</summary>
internal enum JsonLayout
{
    /// <summary>One column for each member that the beginning of the file has. A small file is read completely.</summary>
    Members = 0,

    /// <summary>One column for each member that any object of the file has.</summary>
    AllMembers = 1,

    /// <summary>One column with the whole object.</summary>
    Whole = 2,
}
