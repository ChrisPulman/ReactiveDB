// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Files.Lake;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Opens and compares older states of Delta Lake and Iceberg tables.</summary>
internal static class LakeDialogs
{
    /// <summary>Most states offered in a list. The Details section lists all of them.</summary>
    private const int MaximumChoices = 500;

    /// <summary>Field for the way a state is chosen.</summary>
    private const string By = "by";

    /// <summary>Field for a version or snapshot.</summary>
    private const string Version = "version";

    /// <summary>Field for a branch or tag.</summary>
    private const string Reference = "reference";

    /// <summary>Field for a time.</summary>
    private const string Time = "time";

    /// <summary>Field for the older state.</summary>
    private const string Older = "older";

    /// <summary>Field for the newer state.</summary>
    private const string Newer = "newer";

    /// <summary>Adds an entry for a state and opens it.</summary>
    /// <param name="target">Lake table.</param>
    /// <param name="point">State.</param>
    /// <returns>Completion of the update.</returns>
    internal static Task OpenAsync(CommandTarget target, LakePoint point) =>
        FileEntries.Relation(target) is { } relation ? FileEntries.OpenAsync(target, FileViews.At(relation, point)) : Task.CompletedTask;

    /// <summary>Asks for a state and opens it.</summary>
    /// <param name="target">Lake table.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task ChooseAsync(CommandTarget target)
    {
        if (await ReadAsync(target) is not ({ } relation, { } versions, { } references))
        {
            return;
        }

        var thing = relation.Origin.Kind is FileKind.Delta ? "version" : "snapshot";
        var ways = new List<FormChoice> { new($"A {thing} from the list", Version) };
        if (references.Length != 0)
        {
            ways.Add(new("A branch or tag", Reference));
        }

        ways.Add(new("The table at a time", Time));
        LakePoint? chosen = null;
        var spec = new FormSpec($"Open {relation.Name} at a version", "Open", [
            FormField.Choice(By, "Open", [.. ways]) with { Default = Version },
            FormField.Choice(Version, relation.Origin.Kind is FileKind.Delta ? "Version" : "Snapshot", versions) with
            {
                Help = versions.Length < MaximumChoices ? string.Empty : $"The newest {MaximumChoices:N0} are listed. Details lists all of them.",
                IsVisible = static values => values.Choice<string>(By) == Version,
            },
            FormField.Choice(Reference, "Branch or tag", references) with { IsVisible = static values => values.Choice<string>(By) == Reference },
            FormField.Text(Time, "Date and time") with
            {
                Help = "Your local time. The table is shown the way it was at that moment.",
                Placeholder = $"Such as {Format(TimeProvider.System.GetLocalNow())}",
                IsVisible = static values => values.Choice<string>(By) == Time,
                Validate = static values => values.Choice<string>(By) != Time || ReadTime(values) is not null ? null : "Write a date and time.",
            },
        ])
        {
            Text = "The state becomes another entry in the explorer. The table itself does not change.",
            Submit = async (values, _, token) => chosen = await FindAsync(relation.Origin, values, token).ConfigureAwait(false),
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not null)
        {
            await OpenAsync(target, chosen!);
        }
    }

    /// <summary>Asks for two states and hands them to the comparison of rows.</summary>
    /// <param name="target">Lake table.</param>
    /// <returns>Completion of the comparison.</returns>
    internal static async Task CompareAsync(CommandTarget target)
    {
        if (await ReadAsync(target) is not ({ } relation, { } versions, { } references))
        {
            return;
        }

        FormChoice[] states = [.. versions, .. references];
        if (states.Length < 2 || versions.Length < 2)
        {
            await target.Shell.Dialogs.MessageAsync("There is nothing to compare", $"{relation.Name} has only one version.");
            return;
        }

        var spec = new FormSpec($"Compare versions of {relation.Name}", "Continue", [
            FormField.Choice(Older, "First version", states) with { Default = states[1].Value },
            FormField.Choice(Newer, "Second version", states) with { Default = states[0].Value },
        ])
        {
            Text = "Both versions become entries in the explorer. If the table has no key, you choose next which columns identify a row.",
            Validate = static values => Equals(values[Older], values[Newer]) ? "Choose two different versions." : null,
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not { } answer)
        {
            return;
        }

        var older = await FileEntries.AddAsync(target, FileViews.At(relation, answer.Choice<LakePoint>(Older)!));
        var newer = await FileEntries.AddAsync(target, FileViews.At(relation, answer.Choice<LakePoint>(Newer)!));
        await DataCompare.Open(target.Shell, new(target.Source, older), new(target.Source, newer));
    }

    /// <summary>Reads the states of a table.</summary>
    /// <param name="target">Lake table.</param>
    /// <returns>The table with its versions and references, or null values when it could not be read.</returns>
    private static async Task<(FileRelation? Relation, FormChoice[]? Versions, FormChoice[]? References)> ReadAsync(CommandTarget target)
    {
        if (FileEntries.Relation(target) is not { } relation)
        {
            return default;
        }

        var origin = relation.Origin;
        var (succeeded, states) = await target.Shell.Work.RunAsync(
            $"Reading the versions of {relation.Name}",
            token => Task.Run(() => origin.Kind is FileKind.Delta ? DeltaAsync(origin.Path, token) : IcebergAsync(origin.Path, token), token));
        return succeeded ? (relation, states.Versions, states.References) : default;
    }

    /// <summary>Lists the versions of a Delta Lake table.</summary>
    /// <param name="path">Directory of the table.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices, newest first.</returns>
    private static async Task<(FormChoice[] Versions, FormChoice[] References)> DeltaAsync(string path, CancellationToken cancellationToken)
    {
        var log = await DeltaLog.ReadAsync(path, null, cancellationToken).ConfigureAwait(false);
        var choices = new List<FormChoice>();
        for (var index = log.Versions.Count - 1; index >= 0 && choices.Count < MaximumChoices; index--)
        {
            var version = log.Versions[index];
            choices.Add(new(Describe($"Version {version.Number}", version.Time, version.Operation), new LakePoint(version.Number)));
        }

        return ([.. choices], []);
    }

    /// <summary>Lists the snapshots, branches and tags of an Iceberg table.</summary>
    /// <param name="path">Metadata file.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices, newest first.</returns>
    private static async Task<(FormChoice[] Versions, FormChoice[] References)> IcebergAsync(string path, CancellationToken cancellationToken)
    {
        var metadata = await IcebergMetadata.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        var choices = new List<FormChoice>();
        for (var index = metadata.Snapshots.Count - 1; index >= 0 && choices.Count < MaximumChoices; index--)
        {
            var snapshot = metadata.Snapshots[index];
            choices.Add(new(Describe($"Snapshot {snapshot.Id}", snapshot.Time, snapshot.Operation), new LakePoint(snapshot.Id)));
        }

        var references = metadata.References.ConvertAll(static reference =>
            new FormChoice($"{(reference.IsBranch ? "Branch" : "Tag")} {reference.Name}: snapshot {reference.Snapshot}", new LakePoint(null, reference.Name)));
        return ([.. choices], [.. references]);
    }

    /// <summary>Describes a state in one line, because a list of choices shows nothing else.</summary>
    /// <param name="state">Name of the state.</param>
    /// <param name="time">Time of the change, or null.</param>
    /// <param name="operation">What has changed, or an empty string.</param>
    /// <returns>Text such as <c>Version 3: 2026-01-02 10:00:00, WRITE</c>.</returns>
    private static string Describe(string state, DateTimeOffset? time, string operation)
    {
        var moment = time is { } at ? Format(at) : string.Empty;
        var separator = moment.Length == 0 || operation.Length == 0 ? string.Empty : ", ";
        return moment.Length + operation.Length == 0 ? state : $"{state}: {moment}{separator}{operation}";
    }

    /// <summary>Writes a time as the list of versions does.</summary>
    /// <param name="time">Time.</param>
    /// <returns>Text such as <c>2026-01-02 10:00:00</c>.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Format(DateTimeOffset time) => time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Finds the chosen state.</summary>
    /// <param name="origin">Lake table.</param>
    /// <param name="values">Values of the form.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The state.</returns>
    /// <exception cref="InputException">The table is newer than the chosen time.</exception>
    private static async Task<LakePoint> FindAsync(FileOrigin origin, FormValues values, CancellationToken cancellationToken) => values.Choice<string>(By) switch
    {
        Reference => values.Choice<LakePoint>(Reference)!,
        Version => values.Choice<LakePoint>(Version)!,
        _ => await FileViews.FindAsync(origin, ReadTime(values)!.Value, cancellationToken).ConfigureAwait(false)
            ?? throw new InputException("The table did not exist at that time. Choose a later time."),
    };

    /// <summary>Reads the time. Lists show whole seconds, so everything that happened in the written second belongs to it.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>The end of the second, or null when the text is not a time.</returns>
    private static DateTimeOffset? ReadTime(FormValues values) =>
        DateTimeOffset.TryParse(values.Text(Time), CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var time) ? time.AddSeconds(1).AddTicks(-1) : null;
}
