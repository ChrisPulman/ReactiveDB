// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;

namespace ReactiveDB.UI.Updates;

/// <summary>Owns a single download and publishes changes on the window dispatcher.</summary>
internal sealed class DesktopUpdates : IDisposable
{
    /// <summary>Progress after integrity verification.</summary>
    private const int Complete = 100;

    /// <summary>Release provider.</summary>
    private readonly IUpdateSource _source;

    /// <summary>Published installation, absent in development.</summary>
    private readonly IUpdateInstallation? _installation;

    /// <summary>Daily scheduler clock.</summary>
    private readonly TimeProvider _clock;

    /// <summary>Window lifetime cancellation.</summary>
    private readonly CancellationTokenSource _shutdown = new();

    /// <summary>Daily check schedule.</summary>
    private ITimer? _timer;

    /// <summary>Verified package available to install.</summary>
    private UpdatePackage? _package;

    /// <summary>Whether Install was chosen.</summary>
    private bool _restart;

    /// <summary>Whether to report this check to the user.</summary>
    private bool _manual;

    /// <summary>Installation failure retained for the current manual check.</summary>
    private string? _failure;

    /// <summary>Whether a request is active.</summary>
    private bool _busy;

    /// <summary>Whether this window has closed.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="DesktopUpdates"/> class.</summary>
    internal DesktopUpdates()
        : this(new ReleaseClient(), UpdateInstallation.Current, TimeProvider.System)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DesktopUpdates"/> class.</summary>
    /// <param name="source">Release source.</param>
    /// <param name="installation">Installation or null for a development build.</param>
    /// <param name="clock">Scheduler clock.</param>
    internal DesktopUpdates(IUpdateSource source, IUpdateInstallation? installation, TimeProvider clock)
    {
        _source = source;
        _installation = installation;
        _clock = clock;
    }

    /// <summary>Raised on the UI thread when status changes.</summary>
    internal event EventHandler? Changed;

    /// <summary>Gets the application or release version.</summary>
    internal string? Version { get; private set; }

    /// <summary>Gets the download percentage.</summary>
    internal int Progress { get; private set; }

    /// <summary>Gets a value indicating whether installation is available.</summary>
    internal bool Ready => _package is not null;

    /// <summary>Gets the result of the latest manual check.</summary>
    internal string? Message { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _closed = true;
        _timer?.Dispose();
        if (_shutdown.IsCancellationRequested)
        {
            return;
        }

        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    /// <summary>Starts the requested operation.</summary>
    /// <param name="automatic">Whether to enable scheduled checks.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Start(bool automatic) => SetAutomatic(automatic);

    /// <summary>Schedules or cancels daily checks.</summary>
    /// <param name="automatic">Whether to enable scheduled checks.</param>
    internal void SetAutomatic(bool automatic)
    {
        _timer?.Dispose();
        _timer = null;
        if (!automatic || _installation is null || _closed)
        {
            return;
        }

        var day = TimeSpan.FromDays(1);
        _timer = _clock.CreateTimer(_ => Dispatch(() => Begin(false)), null, day, day);
        Begin(false);
    }

    /// <summary>Checks now and reports the result.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Check() => Begin(true);

    /// <summary>Requests a restart after normal shutdown.</summary>
    internal void RequestInstall() => _restart = Ready;

    /// <summary>Clears restart intent after a cancelled close.</summary>
    internal void CancelInstall() => _restart = false;

    /// <summary>Confirms startup on first display.</summary>
    internal void OnOpened()
    {
        if (_installation is not null)
        {
            _ = Task.Run(() =>
            {
                if (_installation.Confirm() is { } notice)
                {
                    Dispatch(() =>
                    {
                        if (!_closed)
                        {
                            Message = notice;
                            Changed?.Invoke(this, EventArgs.Empty);
                        }
                    });
                }
            });
        }
    }

    /// <summary>Hands verified work to the helper after actual closure.</summary>
    internal void OnClosed()
    {
        if (!_closed && _package is not null)
        {
            _installation?.Queue(_package, _restart);
        }

        _closed = true;
    }

    /// <summary>Displays verified availability and download progress.</summary>
    /// <param name="version">Release version.</param>
    /// <param name="progress">Version and percentage callback.</param>
    internal void Report(string version, int progress)
    {
        if (_closed)
        {
            return;
        }

        Version = version;
        Progress = progress;
        Message = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Posts a state change to the UI thread.</summary>
    /// <param name="action">UI callback.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Dispatch(Action action) => Dispatcher.UIThread.Post(action);

    /// <summary>Coalesces manual and scheduled checks.</summary>
    /// <param name="manual">Whether to report the result.</param>
    private void Begin(bool manual)
    {
        if (_closed)
        {
            return;
        }

        _manual |= manual;
        if (manual)
        {
            _failure ??= _installation?.TakeFailure();
            Message = _installation is null ? "Automatic updates are unavailable for this build." : "Checking for updates…";
            Changed?.Invoke(this, EventArgs.Empty);
        }

        if (_busy || _installation is null)
        {
            return;
        }

        _busy = true;
        var token = _shutdown.Token;
        _ = Task.Run(() => DownloadAsync(_installation, token), token);
    }

    /// <summary>Retrieves the release outside the UI thread.</summary>
    /// <param name="installation">Current installation.</param>
    /// <param name="token">Shutdown token.</param>
    /// <returns>Completion of the check.</returns>
    private async Task DownloadAsync(IUpdateInstallation installation, CancellationToken token)
    {
        try
        {
            var package = await _source.FetchAsync(
                installation.Version,
                installation.Rid,
                installation.Cache,
                (version, percent) => Dispatch(() => Report(version, percent)),
                token);
            var writable = package is null || installation.CanReplace();
            Dispatch(() =>
            {
                if (package is not null && !_closed)
                {
                    Version = package.Version;
                    Progress = Complete;
                    _package = writable ? package : null;
                }

                var result = Ready ? "The update is ready to install." : "No newer release is available.";
                var message = writable ? result : "This location cannot be updated. Move the app to a writable folder or use the download page.";
                Finish(message);
            });
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            var message = error is FileNotFoundException
                ? "No complete release is available yet."
                : error.Message;
            Dispatch(() =>
            {
                Version = _package?.Version;
                Progress = _package is null ? 0 : Complete;
                Finish(message);
            });
        }
    }

    /// <summary>Completes the active request.</summary>
    /// <param name="message">Result to display.</param>
    private void Finish(string message)
    {
        if (_closed)
        {
            return;
        }

        _busy = false;
        Message = _manual ? _failure ?? message : null;
        _failure = null;
        _manual = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
