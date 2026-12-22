// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Declares one nullable SQL column returned by an application table function.</summary>
/// <param name="Name">Simple ASCII SQL identifier.</param>
/// <param name="Type">Exact non-null primitive CLR type.</param>
[System.Diagnostics.DebuggerDisplay("{Name}: {Type.Name}")]
public sealed record ApplicationTableColumn(string Name, Type Type);
