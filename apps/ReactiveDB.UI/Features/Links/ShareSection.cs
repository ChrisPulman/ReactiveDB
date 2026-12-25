// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Links;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Links;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Features.Links;

/// <summary>The part of a source page that shares the database with others.</summary>
internal sealed class ShareSection : ISection
{
    /// <summary>Identity of the section.</summary>
    internal const string Id = "share";

    /// <summary>Time between two looks at the clients and their requests while the section is visible. Busy clients come and go many times a second.</summary>
    private static readonly TimeSpan ActivityInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>What the section belongs to.</summary>
    private readonly SectionContext _context;

    /// <summary>Certificates and shared databases of the application.</summary>
    private readonly LinkCenter _center;

    /// <summary>Content of the section.</summary>
    private readonly ShareView _view;

    /// <summary>Subscriptions to the shared database.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Looks at the activity.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = ActivityInterval };

    /// <summary>Completes when the definition was read for the first time.</summary>
    private readonly Task _loading;

    /// <summary>Shared database with its forms, or null until the definition was read.</summary>
    private ShareScope? _scope;

    /// <summary>Requests that are shown, newest first.</summary>
    private LinkCall[] _calls = [];

    /// <summary>Number of requests that are shown.</summary>
    private long _shown;

    /// <summary>Whether the section shows that the database is shared.</summary>
    private bool _isRunning;

    /// <summary>Whether a client came or went since the facts were read.</summary>
    private bool _isStale;

    /// <summary>Whether facts are being read.</summary>
    private bool _reading;

    /// <summary>Number of times that something has changed.</summary>
    private int _requests;

    /// <summary>Whether the section was closed.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="ShareSection"/> class.</summary>
    /// <param name="context">What the section belongs to.</param>
    /// <param name="center">Certificates and shared databases of the application.</param>
    internal ShareSection(SectionContext context, LinkCenter center)
    {
        _context = context;
        _center = center;
        var header = ShareHeader.Create(() => _ = ToggleAsync(), () => Run(ShareForms.ChangeAsync), (text, name) => Run(scope => scope.CopyAsync(text, name)));
        header.Show(null, context.Session.Name);
        _view = ShareView.Create(header, CreateActions(), context.Shell.Work.Report);
        _timer.Tick += (_, _) => ShowActivity();
        _loading = LoadAsync();
    }

    /// <inheritdoc/>
    public Control View => _view;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => [_view.Header, _view.Switch, _view.Current];

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _closed = true;
        _timer.Stop();
        await _loading;
        _subscriptions.Dispose();
        _view.Dispose();
    }

    /// <inheritdoc/>
    public void Focus()
    {
        if (_scope is { Definition.IsSetUp: true })
        {
            _view.Current.FocusRows();
        }
        else if (!_view.Header.Toggle.Focus())
        {
            // The button works when the definition was read.
            _ = FocusFinder.Focus(_view.Switch);
        }
    }

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        _timer.IsEnabled = isVisible;
        if (isVisible)
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>Runs a form of the section after the definition was read.</summary>
    /// <param name="form">Form.</param>
    /// <returns>Completion of the form.</returns>
    internal async Task RunAsync(Func<ShareScope, Task> form)
    {
        await _loading;
        if (_scope is { } scope && !_closed)
        {
            await form(scope);
        }
    }

    /// <summary>Sets up sharing if that has not happened yet.</summary>
    /// <returns>Completion of the form.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task SetUpAsync() => RunAsync(scope => scope.Definition.IsSetUp ? Task.CompletedTask : StartAsync(scope));

    /// <summary>Shares a query or table as a new operation.</summary>
    /// <param name="start">Name and SQL.</param>
    /// <returns>Completion of the form.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task AddAsync(OperationStart start) => RunAsync(async scope =>
    {
        _view.Go(ShareView.OperationsTab);
        _ = await OperationForms.EditAsync(scope, null, start);
    });

    /// <summary>Runs a form without waiting for it.</summary>
    /// <param name="form">Form.</param>
    private void Run(Func<ShareScope, Task> form) => _ = RunAsync(form);

    /// <summary>Runs a form for the operation of a row.</summary>
    /// <param name="row">Row.</param>
    /// <param name="form">Form.</param>
    private void RunOn(int row, Func<ShareScope, SharedOperation, Task> form)
    {
        if (Operation(row) is { } operation)
        {
            Run(scope => form(scope, operation));
        }
    }

    /// <summary>Runs a form for the client of a row.</summary>
    /// <param name="row">Row.</param>
    /// <param name="form">Form.</param>
    private void RunOn(int row, Func<ShareScope, SharedClient, Task> form)
    {
        if (Client(row) is { } client)
        {
            Run(scope => form(scope, client));
        }
    }

    /// <summary>Reads the definition and follows its changes.</summary>
    /// <returns>Completion of the first display.</returns>
    private async Task LoadAsync()
    {
        var database = await Task.Run(() => _center.For(_context.Session));
        if (_closed)
        {
            return;
        }

        _scope = new(_context.Shell, _center, database);
        var scheduler = AvaloniaScheduler.For(Dispatcher.UIThread);
        _ = database.Definition.ObserveOn(scheduler).Subscribe(_ => Refresh()).DisposeWith(_subscriptions);
        _ = database.Changed.ObserveOn(scheduler).Subscribe(_ => OnChanged()).DisposeWith(_subscriptions);
        _ = _center.Certificates.Changed.ObserveOn(scheduler).Subscribe(_ => Refresh()).DisposeWith(_subscriptions);
        await RefreshAsync();
    }

    /// <summary>Reads the facts again without waiting.</summary>
    private void Refresh() => _ = RefreshAsync();

    /// <summary>Reads the facts and shows them. Changes during a read lead to one more read.</summary>
    /// <returns>Completion of the display.</returns>
    private async Task RefreshAsync()
    {
        _requests++;
        if (_reading || _scope is not { } scope)
        {
            return;
        }

        _reading = true;
        try
        {
            int answered;
            do
            {
                answered = _requests;
                _isStale = false;
                var total = scope.Database.Activity.Total;
                var (facts, calls) = await Task.Run(() => (ShareFacts.Read(scope.Database, _center.Certificates), scope.Database.Activity.Latest()));
                if (_closed)
                {
                    return;
                }

                // New requests come first, so the chosen one moves down. The list keeps the same objects.
                var chosen = _view.ChosenCall;
                var place = chosen < 0 || chosen >= _calls.Length ? -1 : Array.FindIndex(calls, call => ReferenceEquals(call, _calls[chosen]));
                _shown = total;
                _isRunning = facts.IsRunning;
                _calls = calls;
                _view.Show(facts, scope.Name, calls, place < 0 ? 0 : place - chosen);
            }
            while (answered != _requests);
        }
        catch (Exception error)
        {
            _context.Shell.Work.Report(error);
        }
        finally
        {
            _reading = false;
        }
    }

    /// <summary>Shows at once that sharing started or stopped, and clients at the next look.</summary>
    private void OnChanged()
    {
        _isStale = true;
        if (_scope is { } scope && scope.Database.IsRunning != _isRunning)
        {
            Refresh();
        }
    }

    /// <summary>Shows new requests, and who is connected.</summary>
    private void ShowActivity()
    {
        if (_scope is { } scope && (_isStale || scope.Database.Activity.Total != _shown))
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>Starts or stops sharing, or asks for the first settings.</summary>
    /// <returns>Completion of the change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task ToggleAsync() => RunAsync(async scope =>
    {
        if (!scope.Definition.IsSetUp)
        {
            await StartAsync(scope);
        }
        else if (scope.Database.IsRunning)
        {
            _ = await ShareForms.StopAsync(scope);
        }
        else
        {
            _ = await scope.RunAsync($"Starting to share {scope.Name}", $"{scope.Name} is shared on port {scope.Definition.Port}.", scope.Database.StartAsync);
        }
    });

    /// <summary>Asks for the first settings, then shows what the owner needs next.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>Completion of the form.</returns>
    private async Task StartAsync(ShareScope scope)
    {
        if (!await ShareForms.SetUpAsync(scope))
        {
            return;
        }

        await RefreshAsync();
        _view.Go(scope.Definition.Operations.Count == 0 ? ShareView.OperationsTab : ShareView.ClientsTab);
        _view.Current.FocusRows();
    }

    /// <summary>Describes the actions of the lists.</summary>
    /// <returns>The actions.</returns>
    private ShareActions CreateActions() => new(OperationActions(), ClientActions(), ActivityActions(), CertificateActions());

    /// <summary>Describes the actions for operations.</summary>
    /// <returns>The actions.</returns>
    private LinkAction[] OperationActions() =>
    [
        new("Add operation…", "Share the rows of a table, a query or a command", _ => Run(static scope => OperationForms.EditAsync(scope, null))),
        new("Test", "Run it here as a client would. Changes of a command are undone.", row => RunOn(row, OperationForms.TestAsync)) { Applies = IsOperation },
        new("Change…", "Change its SQL or limits (Enter)", row => RunOn(row, static (scope, operation) => OperationForms.EditAsync(scope, operation))) { Applies = IsOperation, IsDefault = true },
        new("Turn off", "Refuse requests for this operation until it is turned on again", row => RunOn(row, OperationForms.SwitchAsync))
        {
            Applies = IsOperation,
            TextFor = row => Operation(row) is { IsEnabled: false } ? "Turn on" : "Turn off",
        },
        new("Remove…", "Stop sharing this operation (Delete)", row => RunOn(row, OperationForms.RemoveAsync)) { Applies = IsOperation, IsRemoval = true },
    ];

    /// <summary>Describes the actions for clients.</summary>
    /// <returns>The actions.</returns>
    private LinkAction[] ClientActions() =>
    [
        new("Invite someone…", "Create an invitation file for a person or program", _ => Run(ClientForms.InviteAsync)),
        new("Change access…", "Change the name and the allowed operations (Enter)", row => RunOn(row, ClientForms.ChangeAsync)) { Applies = IsClient, IsDefault = true },
        new("Withdraw access…", "Close its connection at once and refuse new ones", row => RunOn(row, ClientForms.RevokeAsync))
        {
            Applies = IsClient,
            TextFor = row => Client(row) is { IsRevoked: true } ? "Restore access" : "Withdraw access…",
        },
        new("Remove…", "Remove the client from the list, which also withdraws its access (Delete)", row => RunOn(row, ClientForms.RemoveAsync)) { Applies = IsClient, IsRemoval = true },
        new("Add by certificate…", "Let a client connect that has a certificate already", _ => Run(ClientForms.AddAsync)),
    ];

    /// <summary>Describes the actions for requests.</summary>
    /// <returns>The actions.</returns>
    private LinkAction[] ActivityActions() =>
    [
        new("Show details", "Show the complete result of the request (Enter)", row => _ = _context.Shell.Dialogs.MessageAsync(ShareView.Title(_calls[row]), ShareView.Details(_calls[row])))
        {
            Applies = row => row < _calls.Length,
            IsDefault = true,
        },
        new("Clear the list", $"Forget the requests. The list keeps the latest {LinkActivity.Capacity}.", _ => _scope?.Database.Activity.Clear()),
    ];

    /// <summary>Describes the actions for certificates.</summary>
    /// <returns>The actions.</returns>
    private LinkAction[] CertificateActions() =>
    [
        new("Renew or replace…", "Create new certificates, or use certificates from files", _ => Run(CertificateForms.ReplaceAsync)),
        new("Export…", "Write a certificate to a file, for other programs or as a backup", _ => Run(CertificateForms.ExportAsync)),
    ];

    /// <summary>Finds the operation of a row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The operation, or null.</returns>
    private SharedOperation? Operation(int row) => _scope is { } scope && row < scope.Definition.Operations.Count ? scope.Definition.Operations[row] : null;

    /// <summary>Finds the client of a row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The client, or null.</returns>
    private SharedClient? Client(int row) => _scope is { } scope && row < scope.Definition.Clients.Count ? scope.Definition.Clients[row] : null;

    /// <summary>Reports whether a row still shows an operation.</summary>
    /// <param name="row">Row.</param>
    /// <returns>Whether it does.</returns>
    private bool IsOperation(int row) => Operation(row) is not null;

    /// <summary>Reports whether a row still shows a client.</summary>
    /// <param name="row">Row.</param>
    /// <returns>Whether it does.</returns>
    private bool IsClient(int row) => Client(row) is not null;
}
