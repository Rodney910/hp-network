namespace HpNetwork.Api.Models.HelloProject;

public sealed class HelloProjectManifest
{
    public string Type { get; init; } = "";
    public string Version { get; init; } = "";
    public string GitCommit { get; init; } = "";
    public int SiteId { get; init; }
    public IReadOnlyList<int> NewsYears { get; init; } = [];
    public int NewsTotalCount { get; init; }
    public IReadOnlyList<int> ScheduleYears { get; init; } = [];
    public IReadOnlyList<int> ReleaseYears { get; init; } = [];
    public IReadOnlyList<int> EventYears { get; init; } = [];
}

public sealed class HelloProjectText
{
    public string Type { get; init; } = "";
    public string Content { get; init; } = "";
}

public sealed class HelloProjectLink
{
    public string Link { get; init; } = "";
    public bool TargetBlank { get; init; }
}

public sealed class HelloProjectImage
{
    public string Alt { get; init; } = "";
    public string Url { get; init; } = "";
    public bool HasBorder { get; init; }
}

public sealed class HelloProjectNewsArchive
{
    public string Type { get; init; } = "";
    public int Year { get; init; }
    public IReadOnlyList<HelloProjectNewsItem> Items { get; init; } = [];
}

public sealed class HelloProjectNewsItem
{
    public int Id { get; init; }
    public DateOnly Date { get; init; }
    public string? Flag { get; init; }
    public string Category { get; init; } = "";
    public IReadOnlyList<int> ArtistsSearch { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public HelloProjectText Title { get; init; } = new();
    public HelloProjectLink? Link { get; init; }
}

public sealed class HelloProjectScheduleArchive
{
    public string Type { get; init; } = "";
    public int Year { get; init; }
    public IReadOnlyList<HelloProjectScheduleItem> Items { get; init; } = [];
}

public sealed class HelloProjectScheduleItem
{
    public bool IsUpdate { get; init; }
    public bool IsFc { get; init; }
    public IReadOnlyList<int> ArtistsSearch { get; init; } = [];
    public IReadOnlyList<int> MembersSearch { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public DateOnly Date { get; init; }
    public HelloProjectScheduleTime Schedule { get; init; } = new();
    public string? Status { get; init; }
    public string Category { get; init; } = "";
    public HelloProjectText Title { get; init; } = new();
    public HelloProjectText? Note { get; init; }
    public HelloProjectLink? Link { get; init; }
    public HelloProjectCalendar Calendar { get; init; } = new();
}

public sealed class HelloProjectScheduleTime
{
    public string? Label { get; init; }
    public string? Start { get; init; }
    public string? End { get; init; }
}

public sealed class HelloProjectCalendar
{
    public string? Google { get; init; }
    public string? Ical { get; init; }
}

public sealed class HelloProjectReleaseArchive
{
    public string Type { get; init; } = "";
    public int? Year { get; init; }
    public IReadOnlyList<HelloProjectReleaseItem> Items { get; init; } = [];
}

public sealed class HelloProjectReleaseItem
{
    public int Id { get; init; }
    public IReadOnlyList<int> ArtistsSearch { get; init; } = [];
    public IReadOnlyList<int> ReleaseNamesSearch { get; init; } = [];
    public string ReleaseName { get; init; } = "";
    public DateOnly Date { get; init; }
    public IReadOnlyList<string> Category { get; init; } = [];
    public string CategoryLabel { get; init; } = "";
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public HelloProjectImage Image { get; init; } = new();
    public string? CatalogNo { get; init; }
    public string Link { get; init; } = "";
}
