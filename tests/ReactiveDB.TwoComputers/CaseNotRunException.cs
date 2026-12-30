// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.TwoComputers;

/// <summary>Indicates an unavailable scenario or unmet prerequisite.</summary>
internal sealed class CaseNotRunException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="CaseNotRunException"/> class.</summary>
    public CaseNotRunException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CaseNotRunException"/> class.</summary>
    /// <param name="message">Missing prerequisite.</param>
    public CaseNotRunException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CaseNotRunException"/> class.</summary>
    /// <param name="message">Missing prerequisite.</param>
    /// <param name="innerException">Underlying failure.</param>
    public CaseNotRunException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
