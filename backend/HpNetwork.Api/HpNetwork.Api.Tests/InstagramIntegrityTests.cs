using System.Text.Json;
using HpNetwork.Api.Services;
using HpNetwork.Api.Scraping.Scrapers;
using Xunit;

namespace HpNetwork.Api.Tests;

public sealed class InstagramIntegrityTests
{
    private static readonly InstagramAccount Owner = new("ako", 3, "Ako");
    private static readonly InstagramAccount Group = new("morning", 3, "Morning");
    private static readonly InstagramAccount Guest = new("guest", 29, "Guest");
    private static readonly InstagramAccount[] Catalog = [Owner, Group, Guest];
    private static readonly DateTimeOffset Published = new(2026, 11, 30, 15, 1, 0, TimeSpan.Zero);

    private static InstagramPost Post(InstagramAccount account, int i = 0) =>
        new(i.ToString(), "code" + i, account.GroupId, account.Author, account.Username,
            Published.AddMinutes(i), "caption", [new("one", false, "1"), new("movie", true, "2"),
                new("two", false, "3")]) { OwnerUsername = Owner.Username };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MergingTimelinesIsIndependentOfDiscoveryOrder(bool ownerFirst)
    {
        var owner = Post(Owner) with { Coauthors = ["morning", "MORNING", "ako"] };
        var shared = Post(Group) with { EstimatedDate = true, Published = Published.AddMinutes(-5), Caption = "" };
        var result = Assert.Single(InstagramPost.Restore(ownerFirst ? [owner, shared] : [shared, owner], Catalog));
        Assert.Equal("Ako", result.Author);
        Assert.Equal("ako", result.Username);
        Assert.Equal("morning", Assert.Single(result.Coauthors!));
        Assert.Equal(2, result.Profiles.Length);
        Assert.Equal(Published, result.Published);
        Assert.False(result.EstimatedDate);
        Assert.Equal("caption", result.Caption);
        Assert.Same(result, shared.Merge(result, Catalog));
        foreach (var author in new string?[] { "Ako", "Morning", null })
        {
            var gallery = InstagramGallery.Read([result], 3, author, new(2026, 12, 1), null, f => f);
            Assert.Equal(new[] { 0, 2 }, gallery.Items.Select(p => p.Index));
        }
    }

    [Fact]
    public void FeedIndexesEachAccountOnceAndChecksCursorAgainstGroupAndAuthorTogether()
    {
        var posts = Enumerable.Range(1, 15).Select(i =>
            (Post(Group, i) with { Coauthors = ["guest", "morning"] }).Merge(null, Catalog).ToFeed()).ToArray();
        var view = new FeedIndex.View([], posts, [], posts);
        foreach (var (group, author) in new (int?, string?)[] {
            (null, null), (3, null), (3, "Ａ ko"), (3, "Morning"), (29, "Guest"), (null, "Guest") })
        {
            var first = view.Read(null, "Instagram", group, author)!;
            Assert.Equal(12, first.Items.Length);
            var second = view.Read(first.Next, "Instagram", group, author)!;
            Assert.Null(second.Next);
            Assert.Equal(3, second.Items.Length);
            Assert.Equal(15, first.Items.Concat(second.Items).DistinctBy(post => post.Url).Count());
            Assert.All(first.Items, item => Assert.Equal("Ako", item.Author));
            Assert.Null(view.Read(first.Next, "Instagram", 29, "Ako"));
        }
        Assert.Empty(view.Read(null, null, 3, "Guest")!.Items);
        Assert.Equal("Guest", Assert.Single(view.Read(null, null, 29, null)!.Authors));
    }

    [Fact]
    public void LegacyArchiveEnrichmentRestoresAuthorDateAndCaptionWithoutReplacingMedia()
    {
        var legacy = JsonSerializer.Deserialize<InstagramPost>("""
            {"Id":"1","Shortcode":"ABC","GroupId":3,"Author":"Morning","Username":"morning",
             "Published":"2026-11-30T14:58:00Z","Caption":"short","Media":[{"FileName":"old","Video":false}]}
            """)!;
        var original = Assert.Single(InstagramPost.Restore([legacy], Catalog));
        using var json = JsonDocument.Parse("""
            {"shortcode":"ABC","owner":{"username":"ako"},"coauthors":["morning"],"caption":"全文 🌸",
            "taken_at_timestamp":1791981199,"id":"1","display_url":"https://a.fbcdn.net/post"}
            """);
        var detail = InstagramScraper.ParseDetail(json.RootElement, "ABC");
        var enriched = original.Enrich(detail, Catalog);
        Assert.Equal(1791981199L, enriched.Published.ToUnixTimeSeconds());
        Assert.Equal("全文 🌸", enriched.Caption);
        Assert.Equal("Ako", enriched.Author);
        Assert.Same(original.Media, enriched.Media);
        var restored = JsonSerializer.Deserialize<InstagramPost>(JsonSerializer.Serialize(enriched))!;
        Assert.Equal(2, restored.Profiles.Length);
        Assert.Equal("morning", Assert.Single(restored.Coauthors!));
    }

    [Fact]
    public void MixedCarouselUsesVideoIdWhenPositionsChange()
    {
        var post = Post(Owner);
        var video = new Uri("https://a.fbcdn.net/clip");
        var detail = new InstagramScraper.Detail([null, null], [video, null],
            [new("2", "poster", true), new("1", "photo", false)]);
        Assert.Equal(video, InstagramVideos.VideoFor(detail, post, 1));
        Assert.Null(InstagramVideos.VideoFor(detail, post, 0));
        Assert.Null(InstagramVideos.VideoFor(detail, post with { Media = [new("one", false), new("clip", true)] }, 1));
    }
}
