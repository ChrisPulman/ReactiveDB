// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Asks for the details of a server, a SQLite file or a database link. It can test them and read them from a connection string.</summary>
internal sealed class ConnectForm : IDisposable
{
    /// <summary>Text of the button that tests the connection.</summary>
    private const string TestText = "Test connection";

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Password facility of the operating system, or null.</summary>
    private readonly IPasswordVault? _vault;

    /// <summary>First values.</summary>
    private readonly ConnectStart _start;

    /// <summary>Button that starts and stops a test.</summary>
    private readonly Button _test;

    /// <summary>Form and its result.</summary>
    private readonly ConnectView _view;

    /// <summary>Stops a running test, or null.</summary>
    private CancellationTokenSource? _testing;

    /// <summary>Initializes a new instance of the <see cref="ConnectForm"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="vault">Password facility of the operating system, or null.</param>
    /// <param name="start">First values.</param>
    internal ConnectForm(AppShell shell, IPasswordVault? vault, ConnectStart start)
    {
        _shell = shell;
        _vault = vault;
        _start = start;
        _test = Build.Action(TestText, "Connect once and tell whether it works", () => _ = TestAsync());
        var buttons = Build.Row(
            Build.Action("Paste connection string", "Fill the form from a connection string on the clipboard", () => PasteAsync().Watch()),
            Build.Action("Copy connection string", "Copy the settings for another program, without the password", () => CopyAsync().Watch()));
        _view = ConnectView.Create(CreateForm(start), buttons);
        _view.ShowResult(start.Failure, true);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _testing?.Cancel();
        _testing?.Dispose();
        _view.Dispose();
    }

    /// <summary>Shows the form until its action succeeds or the user cancels.</summary>
    /// <param name="title">Title.</param>
    /// <param name="action">Verb on the primary button.</param>
    /// <param name="submit">Primary action, which runs on a worker thread.</param>
    /// <returns>Whether the action succeeded.</returns>
    internal Task<bool> ShowAsync(string title, string action, Func<FormValues, CancellationToken, Task> submit)
    {
        // Only the password of a known server is missing.
        var isKnown = _start is { Address: not null, OnlySaves: false };
        Action start = isKnown ? () => _view.Form.Focus(ConnectFields.Password) : () => _ = FocusFinder.Focus(_view.Form);
        var options = new DialogOptions { Extra = [_test], Start = start, IsLate = _start.IsLate };
        return _shell.Dialogs.ShowAsync(
            title,
            _view,
            action,
            async (progress, token) =>
            {
                if (_testing is { } testing)
                {
                    await testing.CancelAsync();
                }

                var values = ReadValues();
                progress.Report(new(_start.OnlySaves ? "Saving" : "Connecting"));
                await Task.Run(() => submit(values, token), token);
            },
            options);
    }

    /// <summary>Reads valid values.</summary>
    /// <returns>The values.</returns>
    /// <exception cref="InputException">A field needs attention.</exception>
    private FormValues ReadValues() => _view.Form.Validate() ? _view.Form.Values : throw new InputException("Correct the marked field.");

    /// <summary>Creates a form.</summary>
    /// <param name="start">First values.</param>
    /// <returns>The form.</returns>
    private FormView CreateForm(ConnectStart start)
    {
        var form = FormView.Create(new(string.Empty, string.Empty, ConnectFields.Create(start, _vault)), _shell.Files, null);
        form.Corrected = _shell.Dialogs.ClearFailure;
        return form;
    }

    /// <summary>Connects once, or stops a running test.</summary>
    /// <returns>Completion of the test.</returns>
    private async Task TestAsync()
    {
        if (_testing is { } running)
        {
            await running.CancelAsync();
            return;
        }

        if (!_view.Form.Validate())
        {
            return;
        }

        using var source = new CancellationTokenSource();
        _testing = source;
        _test.Content = "Cancel the test";
        _shell.Dialogs.ClearFailure();
        _view.ShowRunning();
        var (values, changes) = (_view.Form.Values, _view.Changes);
        try
        {
            var text = await Task.Run(() => DescribeAsync(values, source.Token), source.Token);
            ShowResult(text, false, changes);
        }
        catch (Exception) when (source.IsCancellationRequested)
        {
            _view.ShowResult("The test was canceled.", false);
        }
        catch (Exception error)
        {
            ShowResult(ErrorText.For(error), true, changes);
        }
        finally
        {
            _testing = null;
            _test.Content = TestText;
        }
    }

    /// <summary>Shows the result of a test, unless it belongs to earlier settings.</summary>
    /// <param name="text">Result.</param>
    /// <param name="isError">Whether the test failed.</param>
    /// <param name="changes">Number of changes when the test started.</param>
    private void ShowResult(string text, bool isError, int changes)
    {
        var isCurrent = changes == _view.Changes;
        _view.ShowResult(isCurrent ? text : ConnectView.ChangedText, isError && isCurrent);
    }

    /// <summary>Connects and describes the result.</summary>
    /// <param name="values">Form values.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>One sentence.</returns>
    private async Task<string> DescribeAsync(FormValues values, CancellationToken cancellationToken)
    {
        if (ConnectFields.CheckNewFile(values) is { } text)
        {
            return text;
        }

        var address = await ConnectFields.ReadServerAsync(values, _start, _vault, cancellationToken).ConfigureAwait(false);
        var started = TimeProvider.System.GetTimestamp();
        var session = address is null
            ? (await ConnectFields.OpenAsync(values, cancellationToken).ConfigureAwait(false)).Session
            : await SourceFactory.OpenServerAsync(address.Dialect, address.Details, cancellationToken).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            var elapsed = StatusText.Duration(TimeProvider.System.GetElapsedTime(started));
            var version = (session as ProviderSession)?.Version is { Length: > 0 } number ? $"{session.Adapter} {number}" : session.Adapter;
            return $"The connection works. {version} answered in {elapsed}.";
        }
    }

    /// <summary>Fills the form from the clipboard.</summary>
    /// <returns>Completion after the form shows the settings.</returns>
    private async Task PasteAsync()
    {
        try
        {
            var text = TopLevel.GetTopLevel(_view)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
            if (string.IsNullOrWhiteSpace(text))
            {
                _view.ShowNote("The clipboard has no text. Copy a connection string first.", true);
                return;
            }

            var unused = new List<string>();
            Fill(ConnectionText.Parse(text, ConnectFields.ReadServer(_view.Form.Values)?.Dialect, unused), unused);
        }
        catch (Exception error)
        {
            _view.ShowNote(ErrorText.For(error), true);
        }
    }

    /// <summary>Fills the form with the settings of a connection string.</summary>
    /// <param name="address">Server or file.</param>
    /// <param name="unused">Names of the settings that have no effect here.</param>
    private void Fill(ServerAddress address, List<string> unused)
    {
        var isFile = address.Dialect == ProviderDialect.Sqlite;
        if (isFile && _start.OnlySaves)
        {
            _view.ShowNote("This connection string belongs to a SQLite file. Only connections to servers can be saved.", true);
            return;
        }

        var values = _view.Form.Values;
        _shell.Dialogs.ClearFailure();
        _view.Replace(CreateForm(_start with
        {
            Address = address,
            Name = values.Flag(ConnectFields.Saves) || _start.OnlySaves ? values.Text(ConnectFields.Name) : string.Empty,
            KeepsPassword = values.Flag(ConnectFields.Keeps),
        }));
        var remark = unused.Count == 0 ? string.Empty : $" ReactiveDB does not use {string.Join(", ", unused)}.";
        _view.ShowNote($"The form was filled from the connection string.{remark}", false);
        _view.Form.Focus(isFile ? ConnectFields.Target : ConnectFields.Password);
    }

    /// <summary>Copies the settings without the password.</summary>
    /// <returns>Completion of the copy.</returns>
    private async Task CopyAsync()
    {
        if (ConnectFields.ReadServer(_view.Form.Values) is not { } address)
        {
            _view.ShowNote("Only servers have a connection string.", true);
            return;
        }

        try
        {
            if (TopLevel.GetTopLevel(_view)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(ConnectionText.Write(address));
                _view.ShowNote("Copied the connection string without the password.", false);
            }
        }
        catch (Exception error)
        {
            _view.ShowNote(ErrorText.For(error), true);
        }
    }
}
