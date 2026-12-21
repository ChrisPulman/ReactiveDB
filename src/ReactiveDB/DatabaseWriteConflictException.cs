// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reports that an optimistic database write lost a version conflict.</summary>
[System.Diagnostics.DebuggerDisplay("{Message,nq}, BaseVersion = {Attempt.BaseVersion}, LatestVersion = {LatestVersion}")]
public sealed class DatabaseWriteConflictException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseWriteConflictException"/> class.</summary>
    public DatabaseWriteConflictException()
        : base("The database changed before the write attempt could be committed.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseWriteConflictException"/> class.</summary>
    /// <param name="message">Description of the conflict.</param>
    public DatabaseWriteConflictException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseWriteConflictException"/> class.</summary>
    /// <param name="message">Description of the conflict.</param>
    /// <param name="innerException">Underlying failure.</param>
    public DatabaseWriteConflictException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseWriteConflictException"/> class.</summary>
    /// <param name="attempt">Metadata identifying the conflicting attempt.</param>
    /// <param name="latestVersion">Latest database version observed after the conflict.</param>
    public DatabaseWriteConflictException(DatabaseWriteAttempt attempt, long latestVersion)
        : base("The database changed before the write attempt could be committed.")
    {
        Attempt = attempt;
        LatestVersion = latestVersion;
    }

    /// <summary>Gets metadata identifying the conflicting write attempt.</summary>
    public DatabaseWriteAttempt Attempt { get; }

    /// <summary>Gets the latest database version observed after the conflict.</summary>
    public long LatestVersion { get; }
}
