// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Web;

/// <summary>One file of a bucket that the user can choose.</summary>
/// <param name="entry">Listed object.</param>
/// <param name="name">Name after the folder that was listed.</param>
internal sealed class BucketFile(HttpObjectEntry entry, string name)
{
    /// <summary>Gets the listed object with its version.</summary>
    internal HttpObjectEntry Entry { get; } = entry;

    /// <summary>Gets the name after the folder that was listed, with the folders below it.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the size in bytes.</summary>
    internal long Length => Entry.Length;

    /// <summary>Gets or sets a value indicating whether the file is downloaded.</summary>
    internal bool IsChecked { get; set; }
}
