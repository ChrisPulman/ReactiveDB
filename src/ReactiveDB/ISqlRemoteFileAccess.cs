// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Host registration for SQL reads and create-only publication of remote objects.</summary>
public interface ISqlRemoteFileAccess
{
    /// <summary>Gets the maximum encoded size of a published object in bytes.</summary>
    long MaxPublicationBytes { get; }

    /// <summary>Opens one version of a remote object.</summary>
    /// <param name="location">Remote location supplied by SQL.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>A source of independently positioned streams for that version.</returns>
    ValueTask<ISqlRemoteFile> OpenAsync(string location, CancellationToken cancellationToken);

    /// <summary>Publishes a complete, encoded object.</summary>
    /// <param name="location">Remote location supplied by SQL.</param>
    /// <param name="source">Caller-owned stream positioned at the start of the encoded data.</param>
    /// <param name="length">Encoded byte count.</param>
    /// <param name="cancellationToken">Publication cancellation.</param>
    /// <returns>Completion of publication.</returns>
    ValueTask PublishAsync(string location, Stream source, long length, CancellationToken cancellationToken);
}
