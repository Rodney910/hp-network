namespace HpNetwork.Api.Services;

internal static class InstagramGallery
{
    internal sealed record Photo(string Shortcode, int Index, string Author, int GroupId,
        DateTimeOffset Published, DateOnly Date, string ThumbnailUrl, string Source = "Instagram");
    internal sealed record Page(List<Photo> Items, DateOnly? Next);

    internal static IEnumerable<InstagramPost> ForProfile(IEnumerable<InstagramPost> posts, int groupId, string? author)
    {
        var name = AmebloGalleryService.MatchName(author);
        return posts.Where(p => (p.GroupId == groupId &&
            (name is null || AmebloGalleryService.MatchName(p.Author) == name)) ||
            p.Profiles.Any(a => a.GroupId == groupId &&
                (name is null || AmebloGalleryService.MatchName(a.Author) == name)));
    }

    internal static Page Read(IEnumerable<InstagramPost> posts, int groupId, string? author,
        DateOnly month, DateOnly? after, Func<string, string> previewUrl)
    {
        var japan = TimeSpan.FromHours(9);
        var start = new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue), japan);
        var end = after is { } day ? new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), japan)
            : start.AddMonths(1);
        var entries = ForProfile(posts.Where(p => p.Published >= start && p.Published < end), groupId, author)
            .OrderByDescending(p => p.Published).ThenBy(p => p.Shortcode, StringComparer.Ordinal);
        var items = new List<Photo>();
        foreach (var post in entries)
        {
            var date = DateOnly.FromDateTime(post.Published.ToOffset(japan).DateTime);
            for (var index = 0; index < post.Media.Length; index++)
            {
                var media = post.Media[index];
                if (media.Video) continue;
                // Finish the day so new posts cannot shift the next page's offset.
                if (items.Count >= 36 && date != items[^1].Date) return new(items, items[^1].Date);
                items.Add(new(post.Shortcode, index, post.Author, groupId, post.Published, date,
                    previewUrl(media.FileName)));
            }
        }
        return new(items, null);
    }
}
