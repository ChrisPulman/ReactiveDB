// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>A column in the answer of a shared query.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Type">SQL type, such as <c>DATE</c>.</param>
internal sealed record SharedColumn(string Name, string Type);
