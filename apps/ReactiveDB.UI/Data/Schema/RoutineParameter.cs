// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A parameter of a reusable SQL function.</summary>
/// <param name="Name">Name.</param>
/// <param name="Type">Declared type, or null for any type.</param>
/// <param name="Default">Default value as SQL, or null when it must be supplied.</param>
internal sealed record RoutineParameter(string Name, string? Type = null, string? Default = null);
