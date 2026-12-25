// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Tells that rows have to be read again from the start, because a later one did not fit what the first ones showed.</summary>
internal sealed class RestartException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="RestartException"/> class.</summary>
    public RestartException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RestartException"/> class.</summary>
    /// <param name="message">Explanation for the case that the rows cannot be read again.</param>
    public RestartException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RestartException"/> class.</summary>
    /// <param name="message">Explanation for the case that the rows cannot be read again.</param>
    /// <param name="innerException">Cause.</param>
    public RestartException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Gets the position of the table in the file.</summary>
    internal int Table { get; init; }

    /// <summary>Gets what was learned about the rows.</summary>
    internal Func<TransferRows, TransferRows> Change { get; init; } = static rows => rows;
}
