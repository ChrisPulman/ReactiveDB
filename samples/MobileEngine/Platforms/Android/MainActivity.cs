// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if ANDROID
using Android.App;
using Android.OS;
using Android.Widget;

namespace MobileEngine;

/// <summary>Native Android phone and tablet smoke host.</summary>
[Activity(Label = "ReactiveDB Engine Smoke", MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity
{
    /// <summary>Name of the entries in the device log.</summary>
    private const string Tag = "ReactiveDB.Mobile";

    /// <inheritdoc/>
    protected override async void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var status = new TextView(this) { Text = "Running durable engine smoke…" };
        SetContentView(status);
        const int timeoutSeconds = 60;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            status.Text = await EngineSmoke.RunAsync(FilesDir!.AbsolutePath, timeout.Token);
            _ = Android.Util.Log.Info(Tag, status.Text);
            if (Intent?.GetBooleanExtra("lifetime", false) == true)
            {
                await EngineLifetime.RunAsync(FilesDir.AbsolutePath, static text => _ = Android.Util.Log.Info(Tag, text), CancellationToken.None);
            }
        }
        catch (Exception error)
        {
            status.Text = $"FAIL: {error}";
            _ = Android.Util.Log.Error(Tag, status.Text);
        }
    }
}
#endif
