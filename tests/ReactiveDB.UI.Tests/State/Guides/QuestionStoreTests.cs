// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.State.Guides;

namespace ReactiveDB.UI.Tests.State.Guides;

/// <summary>Keeps questions between two starts of the application.</summary>
public sealed class QuestionStoreTests
{
    /// <summary>Name of a question.</summary>
    private const string Name = "Sales per city";

    /// <summary>File with the questions.</summary>
    private const string FileName = "questions.json";

    /// <summary>Name of another question.</summary>
    private const string OtherName = "Other";

    /// <summary>Every part of a question is read again, and names are compared without regard to upper case.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsQuestions()
    {
        const string table = "sales";
        using var directory = new TemporaryDirectory();
        var question = new Question(
            [new(table, table, "main"), new("c", "cities") { Links = [new(new(table, "city_id"), "id")], KeepsAll = true }])
        {
            Fields = [new("city") { Column = new("c", "name") }, new("total") { Column = new(table, "amount"), Total = TotalKind.Sum }],
            Sorts = [new("total", true)],
            Limit = 1,
            IsDistinct = true,
        };
        var store = new QuestionStore(directory.Path);
        await Task.WhenAll(store.SaveAsync(new(OtherName, "shop", "here", new([]))), store.SaveAsync(new(Name, "shop", "here", question)));

        var next = new QuestionStore(directory.Path);
        await Assert.That(string.Join(", ", Array.ConvertAll([.. next.Items], static item => item.Name))).IsEqualTo($"{OtherName}, {Name}");
        var saved = next.Find("SALES PER CITY")!;
        await Assert.That(saved.Location).IsEqualTo("here");
        await Assert.That(saved.Question).IsEquivalentTo(question);
        await next.RemoveAsync(Name);
        await Assert.That(new QuestionStore(directory.Path).Items).HasSingleItem();
    }

    /// <summary>Entries without a needed value are left out, and the others stay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompleteQuestionsAreLeftOut()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(
            directory.File(FileName),
            """[null, {}, {"Name":"Broken","Source":"shop","Location":"here"}, {"Name":"Other","Source":"shop","Location":"here","Question":{"Tables":[]}}]""");
        var store = new QuestionStore(directory.Path);
        await Assert.That(store.Items).HasSingleItem();
        await Assert.That(store.Find("broken")).IsNull();
        await Assert.That(store.Find(OtherName)).IsNotNull();
    }

    /// <summary>Two windows that are open at the same time keep the questions of each other.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowsShareTheFile()
    {
        using var directory = new TemporaryDirectory();
        var (first, second) = (new QuestionStore(directory.Path), new QuestionStore(directory.Path));
        await first.SaveAsync(new(Name, string.Empty, string.Empty, new([])));
        await second.SaveAsync(new(OtherName, string.Empty, string.Empty, new([])));
        await Assert.That(new QuestionStore(directory.Path).Find(Name)).IsNotNull();
        await Assert.That(second.Find(Name)).IsNotNull();
    }

    /// <summary>A file that cannot be opened at the moment is not replaced, and the caller learns that nothing was saved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LockedFileKeepsItsQuestions()
    {
        using var directory = new TemporaryDirectory();
        await new QuestionStore(directory.Path).SaveAsync(new(Name, string.Empty, string.Empty, new([])));
        await using (new FileStream(directory.File(FileName), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var store = new QuestionStore(directory.Path);
            await Assert.That(() => store.SaveAsync(new(OtherName, string.Empty, string.Empty, new([])))).Throws<IOException>();
        }

        await Assert.That(new QuestionStore(directory.Path).Find(Name)).IsNotNull();
    }

    /// <summary>An unreadable file is kept beside the new one instead of being lost.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesDamagedFiles()
    {
        const string damaged = "damaged";
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File(FileName), damaged);
        var store = new QuestionStore(directory.Path);
        await Assert.That(store.Items).IsEmpty();
        await store.SaveAsync(new(Name, string.Empty, string.Empty, new([])));
        await Assert.That(await File.ReadAllTextAsync(directory.File("questions.json.unreadable"))).IsEqualTo(damaged);
        await Assert.That(new QuestionStore(directory.Path).Find(Name)).IsNotNull();
    }
}
