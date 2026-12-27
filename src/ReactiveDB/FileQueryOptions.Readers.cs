// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Explicit managed SQL reader registrations.</summary>
public sealed partial class FileQueryOptions
{
    /// <summary>Gets or initializes explicitly registered managed decoders keyed by SQL function name.</summary>
    public IReadOnlyDictionary<string, SqlFileReader> Readers { get; init; } = new Dictionary<string, SqlFileReader>(StringComparer.Ordinal);
}
