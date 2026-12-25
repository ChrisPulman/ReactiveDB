// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Web;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Checks the local names of files from a server.</summary>
public sealed class LocalNamesTests
{
    /// <summary>Letters of a name that is too long.</summary>
    private const int Long = 400;

    /// <summary>Bytes of the longest local name.</summary>
    private const int Longest = 150;

    /// <summary>Folders inside each other, and letters of a folder.</summary>
    private const int Deep = 120;

    /// <summary>Names lose what a file system refuses.</summary>
    /// <param name="name">Name on the server.</param>
    /// <param name="expected">Local name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sales 2026.csv", "sales 2026.csv")]
    [Arguments("a:b*c?.csv", "a_b_c_.csv")]
    [Arguments("a\\b\n.csv", "a_b_.csv")]
    [Arguments("..", "_")]
    [Arguments("", "_")]
    [Arguments("  ", "_")]
    [Arguments(".htaccess", "_.htaccess")]
    [Arguments("con.csv", "_con.csv")]
    [Arguments("LPT1", "_LPT1")]
    [Arguments("name. ", "name")]
    [Arguments("month=01", "month=01")]
    [Arguments("データ.parquet", "データ.parquet")]
    public async Task NamesAreSafe(string name, string expected) => await Assert.That(LocalNames.Safe(name)).IsEqualTo(expected);

    /// <summary>A safe name stays as it is when it is checked again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SafeNamesStaySafe()
    {
        foreach (var name in (string[])[".a", "con", "a. .", new('é', Long), $"{new string('x', Long)}.csv.gz", "a\u202Eb.csv", "😀.csv"])
        {
            var safe = LocalNames.Safe(name);
            await Assert.That(LocalNames.Safe(safe)).IsEqualTo(safe);
            await Assert.That(Encoding.UTF8.GetByteCount(safe)).IsLessThanOrEqualTo(Longest);
        }

        await Assert.That(LocalNames.Safe($"{new string('x', Long)}.csv.gz")).EndsWith("x.csv.gz");
    }

    /// <summary>Folders are kept, steps out of the folder are not possible, and no two files get the same path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PathsAreDifferentAndInside()
    {
        var names = new LocalNames();
        string[] keys = ["month=01/a.csv", "month=01/A.csv", "month=01/a:.csv", "month=01/a_.csv", "../../etc/a.csv", "x", "x/y.csv", "X/y.csv", "/a.csv", "a//b.csv.gz", "a//B.csv.gz"];
        var paths = new List<string>();
        foreach (var key in keys)
        {
            paths.Add(names.Add(key).Replace(Path.DirectorySeparatorChar, '/'));
        }

        await Assert.That(string.Join('|', paths)).IsEqualTo("month=01/a.csv|month=01/A-2.csv|month=01/a_.csv|month=01/a_-2.csv|_/_/etc/a.csv|x|x-2/y.csv|X-3/y.csv|a.csv|a/_/b.csv.gz|a/_/B-2.csv.gz");
    }

    /// <summary>A typed path is refused when Windows would hide the content in another file or write to a device.</summary>
    /// <param name="path">Path.</param>
    /// <param name="suggestion">Suggested name, or null when the path can be used.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(@"C:\Data\sales.dbrx", null)]
    [Arguments(@"\\server\share\sales.2026.csv", null)]
    [Arguments("C:/Data/console.csv", null)]
    [Arguments(@"C:\Data\", null)]
    [Arguments(@"C:\Data\sales 10:30.dbrx", "sales 10_30.dbrx")]
    [Arguments("what?.csv", "what_.csv")]
    [Arguments(@"C:\Data\Aux.dbrx", "_Aux.dbrx")]
    public async Task WindowsRefusesNames(string path, string? suggestion) =>
        await Assert.That(LocalNames.WindowsProblem(path)).IsEqualTo(suggestion is null ? null : $"Windows does not accept this name. Enter another one, such as {suggestion}.");

    /// <summary>Very deep or long folders are left out, so that the path stays usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeepFoldersAreLeftOut()
    {
        var names = new LocalNames();
        await Assert.That(names.Add($"{string.Concat(System.Linq.Enumerable.Repeat("a/", Deep))}x.csv")).IsEqualTo("x.csv");
        await Assert.That(names.Add($"{new string('b', Deep)}/{new string('c', Deep)}/x.csv")).IsEqualTo("x-2.csv");
    }
}
