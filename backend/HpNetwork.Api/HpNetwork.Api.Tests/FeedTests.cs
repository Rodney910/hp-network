using System.Text.Json;
using HpNetwork.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HpNetwork.Api.Tests;

public class FeedTests
{
    [Fact]
    public void AllPagesMatchOriginalQueryForSourceGroupAndNormalizedAuthor()
    {
        var data = Enumerable.Range(0, 180).Select(i => new BlogPost($"post/{i}", "", i % 3 == 0 ? "Ａ B" : "Other",
            i % 11 == 0 ? null : DateTimeOffset.UnixEpoch.AddMinutes(i % 7), "", null, i % 5,
            i % 2 == 0 ? "Instagram" : "Ameblo")).ToArray();
        var view = new FeedIndex.View(data, [], [], data);
        foreach (var source in new string?[] { null, "Ameblo", "Instagram" })
        foreach (var group in new int?[] { null, 1, 3, 999 })
        foreach (var author in new string?[] { null, "ab", "Other", "missing" })
        {
            var groupPosts = data.Where(p => group == null || group == p.GroupId).ToArray();
            var expected = groupPosts.Where(p => (source == null || p.Source == source) &&
                    (author == null || AmebloGalleryService.MatchName(p.Author) == AmebloGalleryService.MatchName(author)))
                .OrderByDescending(p => p.Published).ThenBy(p => p.Url, StringComparer.Ordinal).ToArray();
            string? cursor = null;
            for (var start = 0; start < Math.Max(1, expected.Length); start += 12)
            {
                var page = view.Read(cursor, source, group, author)!;
                Assert.Equal(expected.Skip(start).Take(12), page.Items);
                Assert.Equal(groupPosts.Select(p => p.Source).Distinct().Order(), page.Sources);
                Assert.Equal(groupPosts.Select(p => p.Author).Distinct().Order(), page.Authors);
                Assert.Equal(data.Select(p => p.GroupId).Distinct().Order(), page.Groups);
                cursor = start + 12 < expected.Length ? expected[start + 11].Url : null;
                Assert.Equal(cursor, page.Next);
            }
        }
        Assert.Null(view.Read("missing", null, null, null));
        Assert.Null(view.Read("post/1", "Instagram", null, null));
        Assert.Null(view.Read("post/1", null, 2, null));
        Assert.Null(view.Read("post/1", null, null, "AB"));
    }

    [Fact]
    public async Task WriterCoalescesAndFlushesLatestSnapshotOnShutdown()
    {
        var dir = Directory.CreateTempSubdirectory("haronavi-feed-");
        var file = Path.Combine(dir.FullName, "posts.json");
        try
        {
            await File.WriteAllTextAsync(file, "[0]");
            await using (var writer = new FeedWriter<int>(file, NullLogger.Instance))
            {
                for (var i = 1; i <= 100; i++) writer.Schedule([i]);
                Assert.Equal("[0]", await File.ReadAllTextAsync(file));
            }
            Assert.Equal(100, Assert.Single(JsonSerializer.Deserialize<int[]>(await File.ReadAllTextAsync(file))!));
            Assert.Single(dir.GetFiles());
        }
        finally { dir.Delete(true); }
    }
}
