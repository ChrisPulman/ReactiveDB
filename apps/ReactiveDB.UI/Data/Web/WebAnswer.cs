// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.UI.Data.Web;

/// <summary>What a server says about an address, without the content.</summary>
/// <param name="Status">Status, or null when no answer arrived.</param>
internal sealed record WebAnswer(HttpStatusCode? Status)
{
    /// <summary>Gets why no answer arrived.</summary>
    internal HttpRequestError Failure { get; init; }

    /// <summary>Gets a value indicating whether the server was silent for too long.</summary>
    internal bool IsLate { get; init; }

    /// <summary>Gets the size of the file, or null when the server does not tell it.</summary>
    internal long? Length { get; init; }

    /// <summary>Gets a value indicating whether the server names the version of the file in a way that can be compared.</summary>
    internal bool HasVersion { get; init; }

    /// <summary>Gets a value indicating whether the server changes the file on its way, for example by compressing it.</summary>
    internal bool IsEncoded { get; init; }

    /// <summary>Gets the address to which the server forwards, or null.</summary>
    internal Uri? Target { get; init; }

    /// <summary>Gets the region of a bucket, or an empty string.</summary>
    internal string Region { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether there is something at the address.</summary>
    internal bool IsFound => Status is HttpStatusCode.OK or HttpStatusCode.PartialContent or HttpStatusCode.RequestedRangeNotSatisfiable;

    /// <summary>Gets a value indicating whether there is certainly nothing at the address.</summary>
    internal bool IsMissing => Status is HttpStatusCode.NotFound or HttpStatusCode.Gone;
}
