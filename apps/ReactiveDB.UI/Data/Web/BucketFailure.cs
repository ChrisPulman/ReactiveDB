// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Web;

/// <summary>A file of a bucket that could not be downloaded.</summary>
/// <param name="Name">Name of the file.</param>
/// <param name="Reason">Reason in plain words.</param>
internal sealed record BucketFailure(string Name, string Reason);
