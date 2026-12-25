// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A parameter of a function or procedure.</summary>
/// <param name="Name">Name, or an empty string when it has none.</param>
/// <param name="Type">Declared type, or an empty string when any type is accepted.</param>
/// <param name="Mode">Direction as SQL, such as IN or OUT.</param>
/// <param name="Default">Default expression, or null.</param>
internal sealed record ParameterModel(string Name, string Type, string Mode, string? Default = null);
