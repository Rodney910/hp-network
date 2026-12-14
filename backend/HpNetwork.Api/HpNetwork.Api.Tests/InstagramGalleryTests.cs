using HpNetwork.Api.Services;
using Xunit;

namespace HpNetwork.Api.Tests;

public class InstagramGalleryTests
{
    private static readonly DateOnly Month = new(2026, 12, 1);
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 15, 0, 0, TimeSpan.Zero);
    private static InstagramPost Post(string code, DateTimeOffset time) =>
        new(code, code, 3, "Ａ B", "account", time, "",
            [new("clip", true), new("one", false), new("clip2", true), new("two", false)]);

    [Fact]
    public void UsesJapanDatesAndOriginalMediaPositions()
    {
        InstagramPost[] posts = [
            Post("before", Start.AddSeconds(-1)), Post("first", Start),
            Post("next", Start.AddDays(31)), Post("last", Start.AddDays(31).AddSeconds(-1)),
            Post("other", Start) with { Author = "Other" }, Post("wrong", Start) with { GroupId = 29 },
            Post("reel", Start) with { Media = [new("video", true)] }
        ];
        var page = InstagramGallery.Read(posts, 3, "ab", Month, null, file => "/" + file);
        Assert.Equal(new[] { "last", "last", "first", "first" }, page.Items.Select(i => i.Shortcode));
        Assert.Equal(new[] { 1, 3, 1, 3 }, page.Items.Select(i => i.Index));
        Assert.Equal("/two", page.Items[^1].ThumbnailUrl);
        Assert.Equal(Month, page.Items[^1].Date);
        Assert.Null(page.Next);
        Assert.Equal(6, InstagramGallery.Read(posts, 3, null, Month, null, f => f).Items.Count);
    }

    [Fact]
    public void PagesKeepWholeDaysAndIgnoreNewerPostsBetweenRequests()
    {
        var posts = Enumerable.Range(0, 19).Select(i => Post(i.ToString(), Start.AddDays(1)))
            .Append(Post("older", Start)).ToArray();
        var first = InstagramGallery.Read(posts, 3, null, Month, null, f => f);
        Assert.Equal(38, first.Items.Count);
        Assert.Equal(Month.AddDays(1), first.Next);
        var second = InstagramGallery.Read(posts.Append(Post("new", Start.AddDays(2))), 3, null, Month, first.Next, f => f);
        Assert.Equal(2, second.Items.Count);
        Assert.All(second.Items, item => Assert.Equal("older", item.Shortcode));
        Assert.Null(second.Next);
    }
}
