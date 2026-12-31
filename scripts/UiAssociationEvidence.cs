// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Registry and shell observations for the installed association.</summary>
/// <param name="Default">The merged extension default.</param>
/// <param name="Choices">The merged Open With ProgIDs.</param>
/// <param name="OpenWith">Whether an Open With application is recorded.</param>
/// <param name="UserChoice">The protected choice, if present.</param>
/// <param name="Command">The application's registered command.</param>
/// <param name="Executable">The effective executable reported by Windows.</param>
internal sealed record UiAssociationEvidence(string? Default, string[] Choices, bool OpenWith, bool UserChoice, string? Command, string? Executable)
{
    /// <summary>The ProgID registered by ReactiveDB.</summary>
    internal const string ProgramId = "ReactiveDB.Database";

    /// <summary>Gets a value indicating whether the profile has an unassociated extension.</summary>
    internal bool IsUnassociated => Default is null && Choices.Length == 0 && !OpenWith && !UserChoice
        && Command is null && Executable is null;

    /// <inheritdoc/>
    public override string ToString() =>
        $"default='{Default}', OpenWithProgids=[{string.Join(", ", Choices)}], OpenWithList={OpenWith}, UserChoice={UserChoice}, command='{Command}', executable='{Executable}'";

    /// <summary>Checks the executable and the fallback association on a fresh profile.</summary>
    /// <param name="path">The installed executable.</param>
    /// <returns>Whether Windows resolves the single registration to that executable.</returns>
    internal bool IsRegisteredFor(string path) =>
        Default == ProgramId && Choices is [ProgramId] && !OpenWith && !UserChoice
        && string.Equals(Command, $"\"{path}\" \"%1\"", StringComparison.OrdinalIgnoreCase)
        && string.Equals(Executable, path, StringComparison.OrdinalIgnoreCase);
}
