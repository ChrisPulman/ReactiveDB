// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>The user stopped waiting after a request was sent. The server can still finish it.</summary>
internal sealed class UnansweredRequestException : OperationCanceledException
{
    /// <summary>Initializes a new instance of the <see cref="UnansweredRequestException"/> class.</summary>
    public UnansweredRequestException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UnansweredRequestException"/> class.</summary>
    /// <param name="message">What was sent.</param>
    public UnansweredRequestException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UnansweredRequestException"/> class.</summary>
    /// <param name="message">What was sent.</param>
    /// <param name="innerException">Cancellation.</param>
    public UnansweredRequestException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UnansweredRequestException"/> class.</summary>
    /// <param name="token">Token that was canceled.</param>
    public UnansweredRequestException(CancellationToken token)
        : base(token)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UnansweredRequestException"/> class.</summary>
    /// <param name="message">What was sent.</param>
    /// <param name="token">Token that was canceled.</param>
    public UnansweredRequestException(string message, CancellationToken token)
        : base(message, token)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="UnansweredRequestException"/> class.</summary>
    /// <param name="message">What was sent.</param>
    /// <param name="innerException">Cancellation.</param>
    /// <param name="token">Token that was canceled.</param>
    public UnansweredRequestException(string message, Exception innerException, CancellationToken token)
        : base(message, innerException, token)
    {
    }
}
