// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Shell;

/// <summary>Finds out that the file of an open database was deleted, moved or renamed, and says so in the pages of the database and before changes are saved.</summary>
internal sealed class MissingFiles : IDisposable
{
    /// <summary>Button that writes the copy.</summary>
    private const string SaveCopyText = "Save a copy…";

    /// <summary>Time between two looks at the files.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>The application.</summary>
    private readonly AppShell _shell;

    /// <summary>Notice above the content of a page.</summary>
    private readonly NoticeBar _notice;

    /// <summary>Databases without their file. Only the interface thread uses them.</summary>
    private readonly HashSet<IDataSession> _missing = [];

    /// <summary>Ends the checks.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Database whose notice is visible, or null.</summary>
    private IDataSession? _shown;

    /// <summary>Initializes a new instance of the <see cref="MissingFiles"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="notice">Notice above the content of a page.</param>
    private MissingFiles(AppShell shell, NoticeBar notice)
    {
        _shell = shell;
        _notice = notice;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
    }

    /// <summary>Starts to watch the files of the open databases.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="notice">Notice above the content of a page.</param>
    /// <returns>The watcher.</returns>
    internal static MissingFiles Watch(AppShell shell, NoticeBar notice)
    {
        var files = new MissingFiles(shell, notice);
        files.RunAsync().Watch();
        return files;
    }

    /// <summary>Reports whether the file of a database is gone while the database is open. It waits for the drive.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether the file no longer exists. The original of a private copy is somewhere else.</returns>
    internal static bool IsMissing(IDataSession session) => session switch
    {
        NativeSession { File: not null, IsCopy: false, Store.Path: { } path } => !File.Exists(path),
        ProviderSession file when file.Provider == ProviderDialect.Sqlite => !File.Exists(file.Location),
        _ => false,
    };

    /// <summary>Explains what happens to a database without its file.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Sentences.</returns>
    internal static string Explain(IDataSession session)
    {
        // SQLite reads a file that is gone only through a connection that is still open, and it closes unused ones.
        var advice = session is ProviderSession
            ? "SQLite can read its rows only for a few minutes. Save a copy now."
            : "What you see is lost when the database closes, unless you save a copy.";
        return $"The file of {session.Name} no longer exists. It was deleted, moved or renamed, or its drive is not connected. {advice}";
    }

    /// <summary>Shows the notice for the active page, or hides it.</summary>
    internal void Show()
    {
        var session = _shell.Pages.Current?.Session;
        if (session is null || !_missing.Contains(session))
        {
            _shown = null;
            _notice.Hide();
            return;
        }

        if (ReferenceEquals(session, _shown))
        {
            return;
        }

        _shown = session;
        _notice.Show(Explain(session), Build.Action(SaveCopyText, "Write everything that the database still has to a new file", () => CopyAsync(session).Watch()));
    }

    /// <summary>Asks before changes are saved to a database without its file.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Whether the changes are saved, and whether the file is missing.</returns>
    internal async Task<(bool Saves, bool IsMissing)> AskAsync(IDataSession session)
    {
        await CheckAsync([session]);
        if (!_missing.Contains(session))
        {
            return (true, false);
        }

        if (session is ProviderSession)
        {
            // SQLite refuses every change to a file that is gone, but it still reads the rows.
            if (await _shell.Dialogs.ConfirmAsync(
                $"The changes to {session.Name} cannot be saved",
                $"{Explain(session)} SQLite stores no changes without the file. Open the copy and enter the changes there. They stay on this page until then.",
                SaveCopyText))
            {
                await CopyAsync(session);
            }

            return (false, true);
        }

        var saves = await _shell.Dialogs.ConfirmAsync(
            $"Save changes without the file of {session.Name}?",
            $"{Explain(session)} The next step asks where to save it.",
            "Save, then save a copy…");
        return (saves, true);
    }

    /// <summary>Asks for a new file and writes everything that the database still has.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Completion of the copy.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task CopyAsync(IDataSession session) =>
        _shell.Commands.RunAsync(session is NativeSession ? CommandIds.SaveCopy : CommandIds.BackUp, new(_shell, session, null, _shell.Pages.Current));

    /// <summary>Looks at the files again and again until the application closes.</summary>
    /// <returns>Completion of the checks.</returns>
    private async Task RunAsync()
    {
        _shell.Steps.BeginAlone();

        // The source of the token is disposed when the application closes, also while files are being looked at.
        var closing = _closing.Token;
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(closing))
            {
                if (_shell.Sources.Items.Count != 0)
                {
                    await CheckAsync([.. _shell.Sources.Items]);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The application closes.
        }
    }

    /// <summary>Looks at the files of databases.</summary>
    /// <param name="sessions">Databases.</param>
    /// <returns>Completion of the check.</returns>
    private async Task CheckAsync(IDataSession[] sessions)
    {
        var missing = await Task.Run(() => Array.FindAll(sessions, IsMissing));
        if (_closing.IsCancellationRequested)
        {
            return;
        }

        foreach (var session in sessions)
        {
            if (Array.IndexOf(missing, session) < 0)
            {
                _ = _missing.Remove(session);
            }
            else if (_missing.Add(session) && !ReferenceEquals(session, _shell.Pages.Current?.Session))
            {
                _shell.Work.Report(Explain(session));
            }
        }

        _ = _missing.RemoveWhere(session => !_shell.Sources.IsOpen(session));
        Show();
    }
}
