// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Row of a table created by an application.</summary>
/// <param name="Id">Key.</param>
/// <param name="Region">Text that several rows share.</param>
/// <param name="Total">Exact number.</param>
/// <param name="Tags">Nested value, or null.</param>
internal sealed record Order(int Id, string Region, decimal Total, string[]? Tags);
