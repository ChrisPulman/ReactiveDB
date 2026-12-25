// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>A file holds more than the limits against damaged and hostile files allow.</summary>
internal sealed class FileLimitException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="FileLimitException"/> class.</summary>
    public FileLimitException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FileLimitException"/> class.</summary>
    /// <param name="message">What was exceeded.</param>
    public FileLimitException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FileLimitException"/> class.</summary>
    /// <param name="message">What was exceeded.</param>
    /// <param name="innerException">Error of the reader.</param>
    public FileLimitException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Gets the full path of the file.</summary>
    internal string FilePath { get; init; } = string.Empty;
}
