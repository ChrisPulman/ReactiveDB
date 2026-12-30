// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>A command was possibly sent, but no usable answer came. It is not a cancellation, because the data can have changed.</summary>
internal sealed class UncertainCommandException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="UncertainCommandException"/> class.</summary>
    public UncertainCommandException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UncertainCommandException"/> class.</summary>
    /// <param name="message">What happened, and that the command may have been executed.</param>
    public UncertainCommandException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UncertainCommandException"/> class.</summary>
    /// <param name="message">What happened, and that the command may have been executed.</param>
    /// <param name="innerException">Why there is no answer.</param>
    public UncertainCommandException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Gets a value indicating whether the server could not be reached afterwards.</summary>
    internal bool IsUnreachable { get; init; }
}
