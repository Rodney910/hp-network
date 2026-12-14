using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models.HelloProject;

namespace HpNetwork.Api.Services;

// The client shares one item list per cached dataset. A replacement list, even
// for the same year, gets its own index. Expired lists can be garbage collected.
internal sealed class ScheduleIndex
{
    private static readonly ConditionalWeakTable<IReadOnlyList<HelloProjectScheduleItem>, Lazy<ScheduleIndex>> Indexes = new();
    private readonly Dictionary<DateOnly, Lazy<ScheduleItemDto[]>> days;
    private readonly ConcurrentDictionary<string, ScheduleItemDto> byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly object scan = new();
    private readonly Lazy<ScheduleItemDto[]>[] directLookup;
    private int nextDay;

    internal static ScheduleIndex For(IReadOnlyList<HelloProjectScheduleItem> archive) =>
        Indexes.GetValue(archive, static items => new(() => new ScheduleIndex(items))).Value;

    private ScheduleIndex(IReadOnlyList<HelloProjectScheduleItem> items)
    {
        days = items.GroupBy(item => item.Date).ToDictionary(group => group.Key,
            group => new Lazy<ScheduleItemDto[]>(() => MapDay(group)));
        directLookup = days.Values.ToArray();
    }

    private ScheduleItemDto[] MapDay(IEnumerable<HelloProjectScheduleItem> items)
    {
        var mapped = items.Select(HelloProjectMapping.ToDto).ToArray();
        foreach (var item in mapped) byId.TryAdd(item.Id, item);
        return mapped.OrderBy(item => item.StartTime ?? "99:99", StringComparer.Ordinal).ToArray();
    }

    internal ScheduleItemDto? Find(string id)
    {
        if (byId.TryGetValue(id, out var item)) return item;
        // A direct link can arrive before the calendar. Stop at the first match
        // and resume from this day on the next miss instead of scanning again.
        lock (scan)
        {
            while (!byId.TryGetValue(id, out item) && nextDay < directLookup.Length)
            {
                _ = directLookup[nextDay].Value;
                nextDay++;
            }
            return item;
        }
    }

    internal static IEnumerable<ScheduleItemDto> Range(ScheduleIndex[] archives, DateOnly from, DateOnly to)
    {
        for (var number = from.DayNumber; number <= to.DayNumber; number++)
        {
            var date = DateOnly.FromDayNumber(number);
            IEnumerable<ScheduleItemDto>? matches = null;
            foreach (var archive in archives)
            {
                if (!archive.days.TryGetValue(date, out var day)) continue;
                matches = matches is null ? day.Value : matches.Concat(day.Value)
                    .OrderBy(item => item.StartTime ?? "99:99", StringComparer.Ordinal);
            }
            if (matches is not null)
                foreach (var item in matches) yield return item;
        }
    }
}
