// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

const string LinkFailure = "Proof cleanup refuses filesystem links.";

var work = Path.GetFullPath("artifacts/update-desktop-proof");

foreach (var name in new[] { "installation", "release-2.0.0", "release-3.0.0", "state" })
{
    var path = Path.Combine(work, name);
    if (Directory.Exists(path))
    {
        Delete(path);
    }
}

foreach (var path in Directory.EnumerateDirectories(work, "installation.reactivedb-update*"))
{
    Delete(path);
}

foreach (var path in Directory.EnumerateFiles(work, "installation.reactivedb-update*"))
{
    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
    {
        throw new IOException(LinkFailure);
    }

    File.Delete(path);
}

File.Delete(Path.Combine(work, "fail-startup"));

var profile = Directory.CreateDirectory(Path.Combine(work, "state/ReactiveDB"));

File.WriteAllText(Path.Combine(profile.FullName, "settings.json"), """
{"AssociateFiles":false,"RestoreEditors":false}
""");

foreach (var version in new[] { "1.0.0", "2.0.0", "3.0.0" })
{
    var target = Path.Combine(work, version == "1.0.0" ? "installation" : $"release-{version}");
    Copy(Path.Combine(work, "fixture-published"), target);
    File.WriteAllText(Path.Combine(target, "fixture-version"), version);
    File.WriteAllText(Path.Combine(target, "release-marker"), version);
    using var executable = new FileStream(Path.Combine(target, "ReactiveDB.UI.exe"), FileMode.Append, FileAccess.Write);
    executable.Write(Encoding.UTF8.GetBytes($"\nReactiveDB isolated desktop lifecycle proof {version}\n"));
}

static void Delete(string path)
{
    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
    {
        throw new IOException(LinkFailure);
    }

    foreach (var child in Directory.EnumerateFileSystemEntries(path))
    {
        if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException(LinkFailure);
        }

        if (Directory.Exists(child))
        {
            Delete(child);
        }
        else
        {
            File.Delete(child);
        }
    }

    Directory.Delete(path);
}

static void Copy(string source, string target)
{
    _ = Directory.CreateDirectory(target);
    foreach (var file in Directory.EnumerateFiles(source))
    {
        if (Path.GetExtension(file) != ".pdb")
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        }
    }

    foreach (var directory in Directory.EnumerateDirectories(source))
    {
        Copy(directory, Path.Combine(target, Path.GetFileName(directory)));
    }
}
