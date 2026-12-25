// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Sources;

/// <summary>The user canceled the question about the rows of a table, so the database is not opened.</summary>
internal sealed class KeyQuestionCanceledException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="KeyQuestionCanceledException"/> class.</summary>
    public KeyQuestionCanceledException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="KeyQuestionCanceledException"/> class.</summary>
    /// <param name="message">Explanation.</param>
    public KeyQuestionCanceledException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="KeyQuestionCanceledException"/> class.</summary>
    /// <param name="message">Explanation.</param>
    /// <param name="innerException">Cause.</param>
    public KeyQuestionCanceledException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
