// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Web;

/// <summary>Fields that several forms for web addresses have.</summary>
internal static class WebFields
{
    /// <summary>Field with the folder for the files.</summary>
    internal const string Folder = "folder";

    /// <summary>Field with the name in this folder.</summary>
    internal const string Name = "name";

    /// <summary>Creates the field for an address.</summary>
    /// <param name="id">Identity.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value.</param>
    /// <returns>The field.</returns>
    internal static FormField Address(string id, string label, string value) => FormField.Text(id, label, value) with
    {
        IsRequired = true,
        Validate = values => WebAddress.Problem(values.Text(id)),
    };

    /// <summary>Creates the field for the folder.</summary>
    /// <param name="folder">First value.</param>
    /// <returns>The field.</returns>
    internal static FormField CreateFolder(string folder) => FormField.Folder(Folder, "Store in") with
    {
        IsRequired = true,
        Default = folder,
        Validate = static values => Path.IsPathFullyQualified(values.Text(Folder)) ? null : "Enter the full path of a folder.",
    };

    /// <summary>Checks a name that the user typed.</summary>
    /// <param name="name">Name.</param>
    /// <returns>What is wrong, or null.</returns>
    internal static string? CheckName(string name) => LocalNames.Safe(name) == name
        ? null
        : $"This name does not work on every computer. Enter one without folders and special characters, such as {LocalNames.Safe(name)}.";

    /// <summary>Finds a name that nothing in a folder has.</summary>
    /// <param name="folder">Folder.</param>
    /// <param name="name">Wanted name.</param>
    /// <returns>The name, or one with a number.</returns>
    internal static string FreeName(string folder, string name)
    {
        var names = new LocalNames();
        string free;
        do
        {
            free = names.Add(name);
        }
        while (Path.Exists(Path.Combine(folder, free)));

        return free;
    }
}
