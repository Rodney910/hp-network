namespace HpNetwork.Api.Services;

// Reuse the local views until their sources change. Older Instagram pages are request-scoped.
public sealed class FeedIndex(BlogFeedService blogs, InstagramPublicFeed instagram, InstagramFeedService legacy,
    InstagramRecentFeed? recent = null)
{
    private readonly object gate = new();
    private const int PageSize = 12;
    private View? current;
    private View? combined;
    private InstagramPost[]? combinedPosts;

    internal View Current
    {
        get
        {
            lock (gate)
            {
                var a = blogs.Posts;
                var c = legacy.Posts;
                if (current is null || !current.Matches(a, Array.Empty<BlogPost>(), c))
                    current = new View(a, Array.Empty<BlogPost>(), c, a.Concat(c));
                return current;
            }
        }
    }

    private static View Combine(IReadOnlyList<BlogPost> a, InstagramPost[] posts, IReadOnlyList<BlogPost> c)
    {
        var codes = posts.Select(p => p.Shortcode).ToHashSet();
        var extras = c.Where(p => !Uri.TryCreate(p.Url, UriKind.Absolute, out var uri) ||
            !codes.Contains(uri.AbsolutePath.TrimEnd('/').Split('/').Last()));
        var items = posts.Select(p => p.ToFeed()).ToArray();
        return new View(a, items, c, a.Concat(items).Concat(extras));
    }

    private View RecentView(InstagramPost[] posts)
    {
        lock (gate)
        {
            var a = blogs.Posts;
            var c = legacy.Posts;
            if (combined is null || combinedPosts != posts || !combined.MatchesSources(a, c))
            {
                combined = Combine(a, posts, c);
                combinedPosts = posts;
                instagram.Remember(posts);
            }
            return combined;
        }
    }

    internal async Task<(Page? Page, bool Unavailable, bool Syncing)> ReadAsync(string? after, string? source,
        int? groupId, string? author, CancellationToken ct)
    {
        if (source is not (null or "Instagram")) return (Current.Read(after, source, groupId, author), false, false);
        if (recent?.ExecuteTask != null)
        {
            var snapshot = recent.Read(groupId, author);
            var local = RecentView(snapshot.Posts).Read(after, source, groupId, author);
            var floor = DateTimeOffset.UtcNow.AddHours(-72);
            if (after == null && source == null && local != null)
            {
                // The first mixed page is safe once every relevant account has covered
                // its oldest row. Do not expose a provisional Ameblo-only cursor.
                var complete = local.Items.Length == PageSize && local.Items[^1].Published >= snapshot.CoveredSince;
                var awaitingInstagram = snapshot.Pending && !complete;
                if (awaitingInstagram || (!blogs.Ready && !blogs.IsUnavailable(groupId)))
                    return (local with { Items = [], Next = null }, false, awaitingInstagram);
                if (complete || !snapshot.HasAccounts || snapshot.Failed)
                {
                    if (complete && local.Next == null) local = local with { Next = local.Items[^1].Url };
                    return (local, snapshot.Failed, false);
                }
                // A sparse window needs older posts to fill the first page in chronological order.
            }
            else if (after == null && local != null &&
                (local.Items.Length > 0 || snapshot.Pending || snapshot.Failed || !snapshot.HasAccounts))
            {
                // Do not advance the cursor past older Instagram posts just because Ameblo
                // already has archived rows beyond the end of the in-memory window.
                if (snapshot.HasAccounts && local.Items.Length > 0)
                {
                    var covered = local.Items.TakeWhile(p => p.Published >= floor).ToArray();
                    if (covered.Length > 0 && covered.Length < local.Items.Length)
                        local = local with { Items = covered, Next = covered[^1].Url };
                    if (local.Next == null && !snapshot.Pending)
                        local = local with { Next = local.Items[^1].Url };
                }
                return (local, snapshot.Failed, snapshot.Pending);
            }
            if (after != null && local?.Next != null && local.Items[^1].Published >= floor)
                return (local, snapshot.Failed, false);
        }
        else await legacy.RefreshAsync(ct);
        var a = blogs.Posts;
        var c = legacy.Posts;
        Page? page = null;
        DateTimeOffset? cursorTime = after is null ? null :
            a.Concat(c).FirstOrDefault(p => p.Url == after)?.Published;
        const string prefix = "https://www.instagram.com/p/";
        if (after != null && after.StartsWith(prefix, StringComparison.Ordinal))
        {
            var code = after[prefix.Length..].TrimEnd('/');
            cursorTime ??= (await instagram.PostAsync(code, ct))?.Published;
        }
        var result = await instagram.QueryAsync(groupId, author, posts =>
        {
            page = Combine(a, posts, c).Read(after, source, groupId, author);
            if (page is null) return cursorTime;
            return page.Next == null ? DateTimeOffset.MinValue : page.Items[^1].Published;
        }, ct, cursor: cursorTime);
        return (page, result.Unavailable, result.Syncing);
    }

    internal sealed record Page(BlogPost[] Items, string? Next, string[] Sources, int[] Groups, string[] Authors);

    internal sealed class View
    {
        private sealed record Membership(int Group, string? Author, string? Key);
        private sealed record Row(BlogPost Post, Membership[] Memberships, int Position);
        private sealed class Section
        {
            public Row[] Rows { get; }
            public string[] Sources { get; }
            public string[] Authors { get; }
            public ILookup<string?, Row> ByAuthor { get; }

            public Section(Row[] rows, int? group = null)
            {
                Rows = rows;
                Sources = rows.Select(r => r.Post.Source).Distinct().Order().ToArray();
                var members = rows.SelectMany(r => r.Memberships.Where(m => group == null || m.Group == group),
                    (row, member) => (row, member)).ToArray();
                Authors = members.Select(x => x.member.Author).OfType<string>().Distinct().Order().ToArray();
                ByAuthor = members.DistinctBy(x => (x.row.Position, x.member.Key))
                    .ToLookup(x => x.member.Key, x => x.row);
            }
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
            Membership[] Memberships(BlogPost post)
            {
                var primary = new Membership(post.GroupId, post.Author, Normalize(post.Author));
                if (post.Profiles is not { Length: > 0 }) return [primary];
                return post.Profiles.Select(a => new Membership(a.GroupId, a.Author, Normalize(a.Author)))
                    .Prepend(primary).Distinct().ToArray();
            }
            var ordered = posts.OrderByDescending(p => p.Published).ThenBy(p => p.Url, StringComparer.Ordinal)
                .Select((p, i) => new Row(p, Memberships(p), i)).ToArray();
            all = new Section(ordered);
            groups = ordered.SelectMany(r => r.Memberships.Select(m => m.Group).Distinct(),
                    (row, group) => (row, group))
                .GroupBy(x => x.group, x => x.row).ToDictionary(g => g.Key, g => new Section(g.ToArray(), g.Key));
            groupIds = groups.Keys.Order().ToArray();
            cursors = ordered.DistinctBy(r => r.Post.Url).ToDictionary(r => r.Post.Url);
        }

        internal bool Matches(IReadOnlyList<BlogPost> a, IReadOnlyList<BlogPost> b, IReadOnlyList<BlogPost> c)
            => MatchesSources(a, c) && ReferenceEquals(instagram, b);

        internal bool MatchesSources(IReadOnlyList<BlogPost> a, IReadOnlyList<BlogPost> c)
            => ReferenceEquals(blogs, a) && ReferenceEquals(legacy, c);

        internal Page? Read(string? after, string? source, int? groupId, string? author)
        {
            var section = groupId is int id ? groups.GetValueOrDefault(id, Empty) : all;
            var name = AmebloGalleryService.MatchName(author);
            var start = 0;
            if (after is not null)
            {
                if (!cursors.TryGetValue(after, out var row) ||
                    (source is not null && source != row.Post.Source) ||
                    !row.Memberships.Any(m => (name == null || name == m.Key) &&
                        (groupId == null || groupId == m.Group))) return null;
                start = row.Position + 1;
            }

            IEnumerable<Row> rows = name is not null ? section.ByAuthor[name] :
                groupId is null ? section.Rows.Skip(start) : section.Rows;
            var items = new List<BlogPost>(PageSize);
            string? next = null;
            foreach (var row in rows)
            {
                if (row.Position < start || (source is not null && source != row.Post.Source)) continue;
                if (items.Count == PageSize) { next = items[^1].Url; break; }
                items.Add(row.Post);
            }
            return new(items.ToArray(), next, section.Sources, groupIds, section.Authors);
        }
    }
}
