// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Opens ReactiveDB files. It helps when a file needs much memory, is in use, is damaged or has tables of a .NET application.</summary>
/// <param name="shell">Application.</param>
/// <param name="memory">Remembered facts about files.</param>
internal sealed class DatabaseOpener(AppShell shell, SourceMemory memory)
{
    /// <summary>Reports whether a path has the extension of a ReactiveDB database.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Whether it is a ReactiveDB database.</returns>
    internal static bool IsDatabase(string path) =>
        Path.GetExtension(path).Equals(SourceFactory.DatabaseExtension, StringComparison.OrdinalIgnoreCase) && !Directory.Exists(path);

    /// <summary>Opens a path when it is a ReactiveDB database.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Whether the path was handled.</returns>
    internal async Task<bool> TryOpenAsync(string path)
    {
        if (!IsDatabase(path))
        {
            return false;
        }

        _ = await OpenAsync(path, false);
        return true;
    }

    /// <summary>Opens a database and shows it in the explorer.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    /// <param name="asksAgain">Whether to ask again about tables of a .NET application.</param>
    /// <returns>The source, or null when it was not opened.</returns>
    internal async Task<IDataSession?> OpenAsync(string path, bool isReadOnly, bool asksAgain = false)
    {
        var inputs = shell.Inputs;
        if (await ReadAsync(path, OptionsFor(path, isReadOnly, asksAgain), inputs) is not { } session)
        {
            return null;
        }

        if (!session.IsCopy && memory.Find(path).WorkingFolder is { } folder && (folder.Length == 0 || Directory.Exists(folder)))
        {
            session.WorkingFolder = folder.Length == 0 ? null : folder;
        }

        await shell.Sources.AddAsync(session, session.IsCopy ? null : new(string.Empty, path, Extra: session.IsReadOnly ? RecentSource.ReadOnly : string.Empty), inputs);
        if (Remarks(session) is { Length: > 0 } remarks)
        {
            shell.Work.Report(remarks);
        }

        return session;
    }

    /// <summary>Opens a database that another source attaches.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="inputs">Number of keys and clicks when the user asked for it.</param>
    /// <returns>The open database, or null.</returns>
    internal async Task<NativeStore?> ReadAsync(string path, long inputs) => (await ReadAsync(path, OptionsFor(path, false, false), inputs))?.Store;

    /// <summary>Opens a database and recognizes problems that the user can solve.</summary>
    /// <param name="open">Opens the database.</param>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Whether the user has given up.</param>
    /// <returns>The outcome.</returns>
    private static async Task<OpenAttempt> AttemptAsync(Func<Task<NativeSession>> open, string path, CancellationToken cancellationToken)
    {
        try
        {
            return new(await SourceList.AcceptAsync(await open().ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        }
        catch (IOException) when (DatabaseFiles.IsLocked(path))
        {
            return new(null, OpenProblem.InUse);
        }
        catch (Exception error) when (path.Length != 0 && DatabaseFiles.IsProtected(error))
        {
            return new(null, OpenProblem.Protected);
        }
        catch (InvalidDataException error)
        {
            return new(null, OpenProblem.Damaged, ErrorText.For(error));
        }
        catch (KeyQuestionCanceledException)
        {
            return new(null, OpenProblem.Canceled);
        }
    }

    /// <summary>Tells what is special about an opened database.</summary>
    /// <param name="session">Open database.</param>
    /// <returns>One or two sentences, or an empty string.</returns>
    private static string Remarks(NativeSession session)
    {
        var tables = session.Store.ApplicationTables;
        if (tables.Count != 0)
        {
            var parts = new List<string>(tables.Count);
            foreach (var table in tables)
            {
                parts.Add(table.Name);
            }

            var names = string.Join(", ", parts);
            return tables.Count == 1
                ? $"{names} was created by a .NET application. It can be read here, but only the application can change its rows."
                : $"{names} were created by a .NET application. They can be read here, but only the application can change their rows.";
        }

        return session.IsReadOnly ? $"{session.Name} is open read-only. Nothing can be changed." : string.Empty;
    }

    /// <summary>Opens a database after asking about its size, and offers ways to continue when that fails.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="options">How to open it.</param>
    /// <param name="inputs">Number of keys and clicks when the user asked for it. A question that comes while the user types must not take the next key.</param>
    /// <returns>The open database, which is not shown yet, or null.</returns>
    private async Task<NativeSession?> ReadAsync(string path, NativeOpenOptions options, long inputs)
    {
        var name = Path.GetFileName(path);
        var estimate = await Task.Run(() => OpenEstimate.For(path));
        if (estimate.IsRisky && !await AcceptsMemoryAsync(name, estimate, shell.Interrupts(inputs)))
        {
            return null;
        }

        var size = StatusText.Size(estimate.FileBytes + estimate.LogBytes);
        while (true)
        {
            var (succeeded, attempt) = await shell.Work.RunAsync(new($"Opening {name}"), (progress, token) =>
            {
                progress.Report(new($"Reading {size}"));
                return AttemptAsync(() => SourceFactory.OpenDatabaseAsync(path, options, token), path, token);
            });
            if (!succeeded || attempt is not { Session: null })
            {
                return attempt?.Session;
            }

            var isLate = shell.Interrupts(inputs);
            switch (attempt.Problem)
            {
                case OpenProblem.InUse when await AskInUseAsync(path, name, isLate) is { } copies:
                {
                    if (copies)
                    {
                        return await OpenCopyAsync(path, name, options);
                    }

                    break;
                }

                case OpenProblem.Protected when await AskProtectedAsync(path, name, isLate):
                {
                    return await OpenCopyAsync(path, name, options);
                }

                case OpenProblem.Damaged when await RecoveryDialog.AskAsync(shell, path, attempt.Reason, isLate):
                {
                    break;
                }

                default:
                {
                    return null;
                }
            }

            // The user has just answered.
            inputs = shell.Inputs;
        }
    }

    /// <summary>Describes how to open a database.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    /// <param name="asksAgain">Whether to ask again about tables of a .NET application.</param>
    /// <returns>The options.</returns>
    private NativeOpenOptions OptionsFor(string path, bool isReadOnly, bool asksAgain) =>
        new() { IsReadOnly = isReadOnly, AskKey = new KeyQuestion(shell, memory, path, asksAgain).AskAsync };

    /// <summary>Asks before a database could exhaust the memory.</summary>
    /// <param name="name">File name.</param>
    /// <param name="estimate">Needed memory.</param>
    /// <param name="isLate">Whether the user has continued with something else.</param>
    /// <returns>Whether to open it.</returns>
    private Task<bool> AcceptsMemoryAsync(string name, OpenEstimate estimate, bool isLate)
    {
        var text = $"A ReactiveDB database is read into memory completely. {name} has {StatusText.Size(estimate.FileBytes + estimate.LogBytes)} on the disk. "
            + $"It needs about {StatusText.Size(estimate.PeakBytes)} while it opens and about {StatusText.Size(estimate.SteadyBytes)} afterwards. "
            + $"This computer has {StatusText.Size(estimate.AvailableBytes)} of free memory. Other programs can become slow, or opening can fail.";
        return shell.Dialogs.ConfirmAsync($"{name} needs a lot of memory", text, "Open anyway", isLate: isLate);
    }

    /// <summary>Finds the source that opened a database by attaching it.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The source and its attachment, or nulls.</returns>
    private (NativeSession? Session, NativeAttachment? Attachment) AttachmentOf(string path)
    {
        foreach (var source in shell.Sources.Items)
        {
            if (source is not NativeSession session)
            {
                continue;
            }

            foreach (var attachment in session.Attachments.Items.Values)
            {
                if (attachment.IsOwned && attachment.Location == path)
                {
                    return (session, attachment);
                }
            }
        }

        return default;
    }

    /// <summary>Asks how to continue when another program has the database open.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="name">File name.</param>
    /// <param name="isLate">Whether the user has continued with something else.</param>
    /// <returns>Whether to open a copy, false to try again, or null to stop.</returns>
    private async Task<bool?> AskInUseAsync(string path, string name, bool isLate)
    {
        var owner = "Another program has it open, and only one program can use a ReactiveDB database at a time.";
        if (AttachmentOf(path) is ({ } session, { } attachment))
        {
            owner = $"It is attached to {session.Name} as {attachment.Alias}. Detach it there to open it on its own.";
        }

        var answer = await ChoiceDialog.AskAsync(
            shell,
            $"{name} is in use",
            owner,
            "Continue",
            [
                new("Open a private copy", "Shows the database as it is now. The copy is read-only and is removed when you close it.", true),
                new("Try again", "Choose this after you closed the database in the other program.", false),
            ],
            isLate: isLate);
        return answer?.Value as bool?;
    }

    /// <summary>Offers a copy of a database in a place where this program may not write.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="name">File name.</param>
    /// <param name="isLate">Whether the user has continued with something else.</param>
    /// <returns>Whether the user wants the copy.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task<bool> AskProtectedAsync(string path, string name, bool isLate) => shell.Dialogs.ConfirmAsync(
        $"{name} cannot be opened in its folder",
        $"ReactiveDB has to write beside a database while it is open, and it is not allowed to write in {Path.GetDirectoryName(path)}."
            + " A private copy shows the same data. The copy is read-only and is removed when you close it.",
        "Open a private copy",
        isLate: isLate);

    /// <summary>Opens a private copy of a database that cannot be opened itself.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="name">File name.</param>
    /// <param name="options">How to open it.</param>
    /// <returns>The open copy, or null.</returns>
    private async Task<NativeSession?> OpenCopyAsync(string path, string name, NativeOpenOptions options)
    {
        var inputs = shell.Inputs;
        var (_, attempt) = await shell.Work.RunAsync(
            new($"Copying and opening {name}"),
            (_, token) => AttemptAsync(() => DatabaseRecovery.OpenCopyAsync(path, options.AskKey, token), string.Empty, token));
        if (attempt is { Session: null, Problem: OpenProblem.Damaged })
        {
            _ = await RecoveryDialog.AskAsync(shell, path, attempt.Reason, shell.Interrupts(inputs));
        }

        return attempt?.Session;
    }
}
