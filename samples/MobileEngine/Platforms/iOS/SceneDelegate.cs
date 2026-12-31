// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if IOS
using System.Globalization;
using Foundation;
using UIKit;

namespace MobileEngine;

/// <summary>Hosts the engine smoke in a native UIKit window.</summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : UIWindowSceneDelegate
{
    /// <inheritdoc/>
    public override UIWindow? Window { get; set; }

    /// <inheritdoc/>
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        var windowScene = (UIWindowScene)scene;
        var controller = new UIViewController();
        var status = new UITextView { Text = "Running durable engine smoke…", Editable = false };
        controller.View = status;
        Window = new(windowScene) { RootViewController = controller };
        Window.MakeKeyAndVisible();
        _ = RunAsync(status);
    }

    /// <summary>Displays the engine smoke outcome on the UIKit thread.</summary>
    /// <param name="status">Result view.</param>
    /// <returns>Smoke completion.</returns>
    private static async Task RunAsync(UITextView status)
    {
        const int timeoutSeconds = 60;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            await Console.Out.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"PROCESS {Environment.ProcessId}"));
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReactiveDB");
            status.Text = await EngineSmoke.RunAsync(directory, timeout.Token);
            await Console.Out.WriteLineAsync(status.Text.AsMemory(), timeout.Token);
            if (NSProcessInfo.ProcessInfo.Arguments.Contains("--lifetime", StringComparer.Ordinal))
            {
                await EngineLifetime.RunAsync(directory, Console.Out.WriteLine, CancellationToken.None);
            }
        }
        catch (Exception error)
        {
            status.Text = $"FAIL: {error}";
            await Console.Out.WriteLineAsync(status.Text);
        }
    }
}
#endif
