// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Views.Model;

/// <summary>Colors of a diagram.</summary>
/// <param name="Background">Space between the tables.</param>
/// <param name="Surface">Background of columns.</param>
/// <param name="Header">Background of table names.</param>
/// <param name="Outline">Outline of tables and color of lines.</param>
/// <param name="Text">Names.</param>
/// <param name="Muted">Types and key marks.</param>
/// <param name="Accent">Outline and lines of the selected table.</param>
/// <param name="Selection">Name of the selected table.</param>
/// <param name="Found">Outline of tables that a search found.</param>
internal sealed record DiagramColors(
    IBrush? Background,
    IBrush? Surface,
    IBrush? Header,
    IBrush? Outline,
    IBrush? Text,
    IBrush? Muted,
    IBrush? Accent,
    IBrush? Selection,
    IBrush? Found);
