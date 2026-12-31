// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounds decoded text retained by file queries.</summary>
public sealed partial class FileQueryOptions
{
    /// <summary>Gets or initializes the maximum UTF-16 characters consumed per CSV record, including syntax and its first terminator.</summary>
    public int MaxRecordCharacters
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = int.MaxValue;

    /// <summary>Gets or initializes the maximum UTF-16 characters retained in a text schema replay prefix.</summary>
    /// <remarks>CSV counts field text and JSON counts source record text. Collection and object overhead is excluded.</remarks>
    public long MaxBufferedCharacters
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = long.MaxValue;
}
