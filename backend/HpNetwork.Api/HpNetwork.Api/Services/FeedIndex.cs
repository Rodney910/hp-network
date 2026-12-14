namespace HpNetwork.Api.Services;

// The three publishers replace their arrays, never mutate them. Build one shared
// view on the first request after a change, keeping request-specific URLs out.
public sealed class FeedIndex(BlogFeedService blogs, InstagramPublicFeed instagram, InstagramFeedService legacy)
{
    private readonly object gate = new();
    private View? current;

    internal View Current
    {
        get
        {
            lock (gate)
            {
                var a = blogs.Posts;
                var b = instagram.Current;
                var c = legacy.Posts;
                if (current is null || !current.Matches(a, b.Items, c))
                {
                    var extras = c.Where(p => !Uri.TryCreate(p.Url, UriKind.Absolute, out var uri) ||
                        !b.ByCode.ContainsKey(uri.AbsolutePath.TrimEnd('/').Split('/').Last()));
                    current = new View(a, b.Items, c, a.Concat(b.Items).Concat(extras));
                }
                return current;
            }
        }
    }

    internal sealed record Page(BlogPost[] Items, string? Next, string[] Sources, int[] Groups, string[] Authors);

    internal sealed class View
    {
        private sealed record Row(BlogPost Post, string? Author, int Position);
        private sealed class Section(Row[] rows)
        {
            public Row[] Rows { get; } = rows;
            public string[] Sources { get; } = rows.Select(r => r.Post.Source).Distinct().Order().ToArray();
            public string[] Authors { get; } = rows.Select(r => r.Post.Author).OfType<string>().Distinct().Order().ToArray();
            public ILookup<string?, Row> ByAuthor { get; } = rows.ToLookup(r => r.Author);
        }

        private readonly IReadOnlyList<BlogPost> blogs, instagram, legacy;
        private readonly Section all;
        private readonly Dictionary<int, Section> groups;
        private readonly Dictionary<string, Row> cursors;
        private readonly int[] groupIds;
        private static readonly Section Empty = new([]);

        internal View(IReadOnlyList<BlogPost> a, IReadOnlyList<BlogPost> b, IReadOnlyList<BlogPost> c,
            IEnumerable<BlogPost> posts)
        {
            (blogs, instagram, legacy) = (a, b, c);
            var names = new Dictionary<string, string?>(StringComparer.Ordinal);
            string? Normalize(string? author)
            {
                if (author is null) return null;
                if (!names.TryGetValue(author, out var key))
                    names[author] = key = AmebloGalleryService.MatchName(author);
                return key;
            }
            var ordered = posts.OrderByDescending(p => p.Published).ThenBy(p => p.Url, StringComparer.Ordinal)
                .Select((p, i) => new Row(p, Normalize(p.Author), i)).ToArray();
            all = new Section(ordered);
            groups = ordered.GroupBy(r => r.Post.GroupId).ToDictionary(g => g.Key, g => new Section(g.ToArray()));
            groupIds = groups.Keys.Order().ToArray();
            cursors = ordered.DistinctBy(r => r.Post.Url).ToDictionary(r => r.Post.Url);
        }

        internal bool Matches(IReadOnlyList<BlogPost> a, IReadOnlyList<BlogPost> b, IReadOnlyList<BlogPost> c)
            => ReferenceEquals(blogs, a) && ReferenceEquals(instagram, b) && ReferenceEquals(legacy, c);

        internal Page? Read(string? after, string? source, int? groupId, string? author)
        {
            var section = groupId is int id ? groups.GetValueOrDefault(id, Empty) : all;
            var name = AmebloGalleryService.MatchName(author);
            var start = 0;
            if (after is not null)
            {
                if (!cursors.TryGetValue(after, out var row) ||
                    (source is not null && source != row.Post.Source) ||
                    (name is not null && name != row.Author) ||
                    (groupId.HasValue && groupId != row.Post.GroupId)) return null;
                start = row.Position + 1;
            }

            IEnumerable<Row> rows = name is not null ? section.ByAuthor[name] :
                groupId is null ? section.Rows.Skip(start) : section.Rows;
            var items = new List<BlogPost>(12);
            string? next = null;
            foreach (var row in rows)
            {
                if (row.Position < start || (source is not null && source != row.Post.Source)) continue;
                if (items.Count == 12) { next = items[^1].Url; break; }
                items.Add(row.Post);
            }
            return new(items.ToArray(), next, section.Sources, groupIds, section.Authors);
        }
    }
}
