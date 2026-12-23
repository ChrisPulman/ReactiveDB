// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Themes.Fluent;

namespace ReactiveDB.UI;

/// <summary>The workbench application.</summary>
internal sealed class App : Application
{
    /// <inheritdoc/>
    public override void Initialize() => Styles.Add(new FluentTheme());
}
