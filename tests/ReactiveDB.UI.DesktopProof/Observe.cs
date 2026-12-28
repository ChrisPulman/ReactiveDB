// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

var work = Path.GetFullPath("artifacts/update-desktop-proof");

if (args.Length > 1)
{
    const int TimeoutSeconds = 60;
    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var watcher = new FileSystemWatcher(work) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
    watcher.Changed += (_, _) => Check();
    watcher.Created += (_, _) => Check();
    watcher.Deleted += (_, _) => Check();
    watcher.Renamed += (_, _) => Check();
    watcher.EnableRaisingEvents = true;
    Check();
    await completion.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));

    void Check()
    {
        try
        {
            var version = Path.Combine(work, "installation/fixture-version");
            var pending = args[1].EndsWith("-pending", StringComparison.Ordinal);
            if (File.Exists(version) && File.ReadAllText(version).Trim() == args[1].Split('-')[0]
                && Directory.Exists(Path.Combine(work, "installation.reactivedb-update")) == pending)
            {
                _ = completion.TrySetResult();
            }
        }
        catch (IOException)
        {
            // Another filesystem event follows an in-progress replacement.
        }
    }
}

var report = new StringBuilder();

foreach (var folder in new[] { "installation", "release-2.0.0", "release-3.0.0" })
{
    var path = Path.Combine(work, folder);
    _ = report.AppendLine(folder);
    foreach (var name in new[] { "fixture-version", "release-marker", "ReactiveDB.UI.exe" })
    {
        var file = Path.Combine(path, name);
        if (!File.Exists(file))
        {
            _ = report.AppendLine($"  {name}: missing");
            continue;
        }

        using var stream = File.OpenRead(file);
        _ = report.AppendLine($"  {name}: {Convert.ToHexString(await SHA256.HashDataAsync(stream))}");
        if (Path.GetExtension(file) != ".exe")
        {
            _ = report.AppendLine($"  value: {(await File.ReadAllTextAsync(file)).Trim()}");
        }
    }
}

foreach (var directory in Directory.EnumerateDirectories(work, "installation.reactivedb*"))
{
    _ = report.AppendLine($"Transaction: {Path.GetFileName(directory)}");
    foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
    {
        _ = report.AppendLine($"  {Path.GetRelativePath(directory, file)}");
    }
}

foreach (var file in Directory.EnumerateFiles(work, "installation.reactivedb*"))
{
    _ = report.AppendLine($"Transaction marker: {Path.GetFileName(file)}");
}

var cacheRoot = Path.Combine(work, "state/ReactiveDB/Updates");

if (Directory.Exists(cacheRoot))
{
    foreach (var file in Directory.EnumerateFiles(cacheRoot, "*", SearchOption.AllDirectories))
    {
        _ = report.AppendLine($"State: {Path.GetRelativePath(cacheRoot, file)}");
    }
}

await File.WriteAllTextAsync(Path.Combine(work, $"{Path.GetFileName(args[0])}-evidence.txt"), report.ToString());
