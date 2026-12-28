// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Xml.Linq;

var root = Path.GetFullPath(args.Length == 0 ? "." : args[0]);

var work = Path.Combine(root, "artifacts", "update-desktop-proof");

var copy = Path.Combine(work, "checkout");

_ = Directory.CreateDirectory(copy);

foreach (var name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "NuGet.Config", "nuget.config", ".editorconfig" })
{
    var source = Path.Combine(root, name);
    if (File.Exists(source))
    {
        File.Copy(source, Path.Combine(copy, name), true);
    }
}

foreach (var name in new[] { "branding", "eng" })
{
    Copy(Path.Combine(root, name), Path.Combine(copy, name));
}

CopyProject(root, "apps/ReactiveDB.UI/ReactiveDB.UI.csproj", copy, []);

static void CopyProject(string root, string relative, string target, HashSet<string> visited)
{
    var project = Path.GetFullPath(relative, root);
    if (!visited.Add(project))
    {
        return;
    }

    var directory = Path.GetDirectoryName(project)!;
    Copy(directory, Path.Combine(target, Path.GetRelativePath(root, directory)));
    foreach (var element in XDocument.Load(project).Descendants("ProjectReference"))
    {
        if (element.Attribute("Include")?.Value is { } reference)
        {
            CopyProject(root, Path.GetFullPath(reference, directory), target, visited);
        }
    }
}

static void Copy(string source, string target)
{
    _ = Directory.CreateDirectory(target);
    foreach (var file in Directory.EnumerateFiles(source))
    {
        File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
    }

    foreach (var dir in Directory.EnumerateDirectories(source))
    {
        if (Path.GetFileName(dir) is "bin" or "obj" || (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
        {
            continue;
        }

        Copy(dir, Path.Combine(target, Path.GetFileName(dir)));
    }
}
