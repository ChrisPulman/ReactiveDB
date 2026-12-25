// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Name and type that the user gave to a column of a text file.</summary>
/// <param name="Name">Name in the result.</param>
/// <param name="Type">SQL type.</param>
internal sealed record TextColumn(string Name, string Type);
