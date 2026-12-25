// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Text sizes chosen by the user. Controls bind to these keys with <see cref="Build.Paint"/>, so a change applies at once.</summary>
internal static class TextSizes
{
    /// <summary>Text size of result grids.</summary>
    internal const string Grid = "RxGridTextSize";

    /// <summary>Text size of SQL editors.</summary>
    internal const string Editor = "RxEditorTextSize";

    /// <summary>Publishes the chosen sizes.</summary>
    /// <param name="resources">Application resources.</param>
    /// <param name="settings">Preferences.</param>
    internal static void Apply(IResourceDictionary resources, Settings settings)
    {
        resources[Grid] = settings.GridTextSize;
        resources[Editor] = settings.EditorTextSize;
    }
}
