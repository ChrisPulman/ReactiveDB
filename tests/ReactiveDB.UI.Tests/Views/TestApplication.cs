// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Headless;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Starts the application without a screen, but with the real text renderer and font, so that text has its real size.</summary>
internal static class TestApplication
{
    /// <summary>Configures the application. The headless session finds this method by its name.</summary>
    /// <returns>The builder.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().UseHeadless(new() { UseHeadlessDrawing = false }).WithInterFont();
}
