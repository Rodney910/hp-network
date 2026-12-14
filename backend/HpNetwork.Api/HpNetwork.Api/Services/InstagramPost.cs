namespace HpNetwork.Api.Services;

public sealed partial record InstagramPost
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    internal InstagramPost Enrich(Scraping.Scrapers.InstagramScraper.Detail detail, InstagramAccount[] catalog)
    {
        if (detail.Restricted) return this;
        var enriched = this with
        {
            OwnerUsername = detail.Owner ?? OwnerUsername,
            Coauthors = detail.Coauthors ?? Coauthors,
            Caption = string.IsNullOrWhiteSpace(detail.Caption) ? Caption : detail.Caption.Trim(),
            Published = detail.Published ?? Published,
            EstimatedDate = EstimatedDate && detail.Published == null
        };
        return enriched.Merge(this, catalog);
    }

    // A timeline is evidence of visibility. Only explicit metadata confirms coauthorship.
    internal InstagramPost Merge(InstagramPost? prior, IReadOnlyList<InstagramAccount> catalog)
    {
        var owner = OwnerUsername ?? prior?.OwnerUsername;
        var coauthors = (Coauthors ?? prior?.Coauthors)?.Where(n => !Names.Equals(n, owner))
            .Distinct(Names).Order(Names).ToArray();
        var profiles = new Dictionary<string, InstagramAccount>(Names);
        void Include(InstagramAccount account)
        {
            profiles[account.Username] = catalog.FirstOrDefault(a => Names.Equals(a.Username, account.Username)) ?? account;
        }

        if (prior != null)
        {
            foreach (var account in prior.Profiles) Include(account);
            if (prior.Profiles.Length == 0) Include(new(prior.Username, prior.GroupId, prior.Author));
        }
        foreach (var account in Profiles) Include(account);
        if (Profiles.Length == 0) Include(new(Username, GroupId, Author));
        foreach (var account in catalog)
            if (Names.Equals(account.Username, owner) || coauthors?.Contains(account.Username, Names) == true)
                profiles[account.Username] = account;

        var links = profiles.Values.OrderBy(a => a.Username, Names).ToArray();
        var primary = links.FirstOrDefault(a => Names.Equals(a.Username, owner));
        var keepDate = EstimatedDate && prior != null;
        var merged = this with
        {
            Username = primary?.Username ?? owner ?? links[0].Username,
            Author = primary?.Author ?? (owner == null ? links[0].Author : "@" + owner),
            GroupId = primary?.GroupId ?? links[0].GroupId,
            Profiles = links, OwnerUsername = owner, Coauthors = coauthors,
            Published = keepDate ? prior!.Published : Published,
            EstimatedDate = keepDate ? prior!.EstimatedDate : EstimatedDate,
            Caption = string.IsNullOrWhiteSpace(Caption) && prior != null ? prior.Caption : Caption
        };
        if (prior is null) return merged;
        if (prior.Profiles.SequenceEqual(links)) merged = merged with { Profiles = prior.Profiles };
        if (prior.Media.SequenceEqual(Media)) merged = merged with { Media = prior.Media };
        if (coauthors != null && prior.Coauthors?.SequenceEqual(coauthors) == true)
            merged = merged with { Coauthors = prior.Coauthors };
        return merged == prior ? prior : merged;
    }

    internal static InstagramPost[] Restore(IEnumerable<InstagramPost> saved, InstagramAccount[] catalog)
    {
        var posts = new Dictionary<string, InstagramPost>();
        var codes = new Dictionary<string, string>();
        foreach (var post in saved)
        {
            if (codes.TryGetValue(post.Shortcode, out var id) && id != post.Id)
                throw new InvalidDataException("Inconsistent Instagram identifiers.");
            codes[post.Shortcode] = post.Id;
            posts.TryGetValue(post.Id, out var prior);
            posts[post.Id] = post.Merge(prior, catalog);
        }
        return posts.Values.OrderByDescending(p => p.Published).ToArray();
    }
}
