// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks the files of dashboards.</summary>
public sealed class DashboardStoreTests
{
    /// <summary>File of the first dashboard.</summary>
    private const string FirstFile = "dashboard.json";

    /// <summary>Source of the tiles.</summary>
    private static readonly TileSource Source = new("shop.dbrx", "ReactiveDB", "/data/shop.dbrx");

    /// <summary>Signs that a file name cannot have on every system.</summary>
    private static readonly SearchValues<char> Forbidden = SearchValues.Create("\\/:*?\"<>|");

    /// <summary>Names that differ in their case, and then in more.</summary>
    private static readonly string[] Names = ["DASHBOARD", "Orders"];

    /// <summary>Tiles keep their settings, order and size in a file that has no credentials.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsDashboards()
    {
        using var folder = new TemporaryDirectory();
        var chart = new ChartSettings(ChartKind.Line, "day", ["total"], "city", ChartAggregate.Sum);
        var first = new DashboardTile("a", "Sales", TileKind.Chart, Source, "SELECT 1", chart, DashboardTile.MostColumns);
        var second = new DashboardTile("b", "Orders", TileKind.Number, Source, "SELECT 2");
        var store = new DashboardStore(folder.Path);
        await store.SaveAsync(new Dashboard("Übersicht 1/2", []).With(first).With(second).Move("b", 0));
        await store.SaveAsync(new("Empty", []));

        var other = new DashboardStore(folder.Path);
        await Assert.That((await other.LoadAsync()).Count).IsEqualTo(0);
        await Assert.That(string.Join(',', other.Names)).IsEqualTo("Empty,Übersicht 1/2");
        var tiles = other.Find("übersicht 1/2").Tiles;
        await Assert.That(tiles[0]).IsEqualTo(second);
        await Assert.That(tiles[1].Chart!.Split).IsEqualTo("city");
        await Assert.That(tiles[1].Width).IsEqualTo(DashboardTile.MostColumns);
        await other.DeleteAsync("Empty");
        await Assert.That(Directory.GetFiles(folder.Path).Length).IsEqualTo(1);
    }

    /// <summary>A file that a person changed is repaired: every tile gets an identity of its own and a size that fits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepairsEditedFiles()
    {
        using var folder = new TemporaryDirectory();
        var path = Path.Combine(folder.Path, "edited.json");
        const string source = "\"Source\":{\"Name\":\"a\",\"Adapter\":\"b\",\"Location\":\"c\"},\"Sql\":\"SELECT 1\"";
        await File.WriteAllTextAsync(
            path,
            $$"""
            {"Name":"  {{new string('n', Dashboard.LongestName + 1)}} ","Tiles":[
              {"Id":"a","Title":"one","Kind":"Number",{{source}},"Width":0,"Height":-5,"Seconds":-1},
              {"Id":"a","Title":"two","Kind":77,{{source}},"Width":2000000000,"Height":99,"Seconds":2147483647},
              {"Id":"","Title":"three","Kind":"Chart",{{source}}}]}
            """);
        var dashboard = await DashboardStore.ReadAsync(path, default);
        await Assert.That(dashboard.Name.Length).IsEqualTo(Dashboard.LongestName);
        var ids = new HashSet<string>();
        foreach (var tile in dashboard.Tiles)
        {
            await Assert.That(tile.Id).IsNotEmpty();
            await Assert.That(ids.Add(tile.Id)).IsTrue();
            await Assert.That(tile.Width).IsBetween(1, DashboardTile.MostColumns);
            await Assert.That(tile.Height).IsBetween(1, DashboardTile.MostRows);
            await Assert.That(tile.Seconds).IsBetween(DashboardTile.FewestSeconds, DashboardTile.MostSeconds);
            await Assert.That(Enum.IsDefined(tile.Kind)).IsTrue();
        }

        await Assert.That(dashboard.Tiles[0].Id).IsEqualTo("a");
    }

    /// <summary>Two files with the same name inside stay two dashboards, and each change goes to its own file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsCopiedFiles()
    {
        using var folder = new TemporaryDirectory();
        var store = new DashboardStore(folder.Path);
        await store.SaveAsync(new(DashboardStore.FirstName, []));
        const int files = 2;
        File.Copy(Path.Combine(folder.Path, FirstFile), Path.Combine(folder.Path, "my copy.json"));
        for (var start = 0; start < files; start++)
        {
            var other = new DashboardStore(folder.Path);
            _ = await other.LoadAsync();
            await Assert.That(string.Join(',', other.Names)).IsEqualTo("Dashboard,Dashboard 2");
            await other.SaveAsync(other.Find("Dashboard 2").With(new($"{start}", $"{start}", TileKind.Number, Source, "SELECT 1")));
            await Assert.That(other.Find("Dashboard 2").Tiles.Count).IsEqualTo(start + 1);
            await Assert.That(other.Find(DashboardStore.FirstName).Tiles.Count).IsEqualTo(0);
        }

        await Assert.That(Directory.GetFiles(folder.Path).Length).IsEqualTo(files);
    }

    /// <summary>A name in any script and a name that Windows reserves can be stored.</summary>
    /// <param name="name">Name of the dashboard.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Ежемесячные продажи по регионам и категориям товаров за год")]
    [Arguments("販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売販売")]
    [Arguments("CON")]
    [Arguments("a/b\\c:d*e?f\"g<h>i|j%.")]
    public async Task StoresEveryName(string name)
    {
        using var folder = new TemporaryDirectory();
        await new DashboardStore(folder.Path).SaveAsync(new(name, []));
        var file = Path.GetFileNameWithoutExtension(Directory.GetFiles(folder.Path)[0]);
        await Assert.That(file.AsSpan().ContainsAny(Forbidden)).IsFalse();
        await Assert.That(file.Equals("con", StringComparison.OrdinalIgnoreCase)).IsFalse();
        var other = new DashboardStore(folder.Path);
        _ = await other.LoadAsync();
        await Assert.That(other.Contains(name)).IsTrue();
    }

    /// <summary>A name that differs only in its case replaces the file, and a failed write does not stop the page from closing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RenamesDashboards()
    {
        using var folder = new TemporaryDirectory();
        var store = new DashboardStore(folder.Path);
        var from = DashboardStore.FirstName;
        await store.SaveAsync(new(from, []));
        foreach (var to in Names)
        {
            await store.RenameAsync(from, to);
            from = to;
            await Assert.That(string.Join(',', store.Names)).IsEqualTo(to);
            await Assert.That(store.Latest).IsEqualTo(to);
            await Assert.That((await DashboardStore.ReadAsync(Directory.GetFiles(folder.Path)[0], default)).Name).IsEqualTo(to);
            await Assert.That(Directory.GetFiles(folder.Path).Length).IsEqualTo(1);
        }

        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "blocked.json"));
        await Assert.That(() => store.SaveAsync(new("Blocked", []))).ThrowsException();
        await store.FlushAsync();
    }

    /// <summary>A damaged file is reported and kept beside a new one with the same name.</summary>
    /// <param name="content">Content of the file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{")]
    [Arguments("[]")]
    [Arguments("{\"Name\":\"Dashboard\"}")]
    [Arguments("{\"Name\":\"Dashboard\",\"Tiles\":[null]}")]
    [Arguments("{\"Name\":\"Dashboard\",\"Tiles\":[{\"Id\":\"a\",\"Title\":\"b\",\"Kind\":\"Number\",\"Source\":null,\"Sql\":\"SELECT 1\"}]}")]
    public async Task KeepsDamagedFiles(string content)
    {
        using var folder = new TemporaryDirectory();
        var path = Path.Combine(folder.Path, FirstFile);
        await File.WriteAllTextAsync(path, content);
        var store = new DashboardStore(folder.Path);
        await Assert.That(string.Join(',', await store.LoadAsync())).IsEqualTo(FirstFile);
        await Assert.That((await store.LoadAsync()).Count).IsEqualTo(0);
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(content);
        await store.SaveAsync(new(DashboardStore.FirstName, []));
        await Assert.That(await File.ReadAllTextAsync($"{path}.damaged")).IsEqualTo(content);
        await Assert.That((await DashboardStore.ReadAsync(path, default)).Name).IsEqualTo(DashboardStore.FirstName);
    }
}
