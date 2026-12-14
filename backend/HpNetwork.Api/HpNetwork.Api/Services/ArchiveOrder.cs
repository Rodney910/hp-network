using System.Runtime.CompilerServices;

namespace HpNetwork.Api.Services;

// Keep sorted references alongside the cached archive, not a second copy of
// every DTO. The API historically breaks date ties by the string form of the ID.
internal sealed class ArchiveOrder<T>(Func<T, DateOnly> date, Func<T, int> id)
{
    private sealed record Orders(Lazy<T[]> Ascending, Lazy<T[]> Descending);
    private readonly ConditionalWeakTable<IReadOnlyList<T>, Orders> indexes = new();

    private IOrderedEnumerable<T> Sort(IEnumerable<T> items, bool ascending) => ascending
        ? items.OrderBy(date).ThenBy(item => id(item).ToString())
        : items.OrderByDescending(date).ThenByDescending(item => id(item).ToString());

    private Orders Create(IReadOnlyList<T> items) => new(
        new(() => Sort(items, true).ToArray()), new(() => Sort(items, false).ToArray()));

    internal IEnumerable<T> Ordered(IReadOnlyList<T> archive, bool ascending)
    {
        var orders = indexes.GetValue(archive, Create);
        return (ascending ? orders.Ascending : orders.Descending).Value;
    }

    internal void Collect(List<T> matches, IReadOnlyList<T> archive, bool ascending,
        Func<T, bool> matchesFilter, int required)
    {
        var boundary = matches.Count;
        foreach (var item in Ordered(archive, ascending))
        {
            if (!matchesFilter(item)) continue;
            if (matches.Count == boundary && boundary > 0 &&
                (ascending ? date(matches[^1]) >= date(item) : date(matches[^1]) <= date(item)))
            {
                // Overlapping years (including ties) still need a stable global sort.
                var combined = matches.Concat(Ordered(archive, ascending).Where(matchesFilter).Take(required));
                var sorted = Sort(combined, ascending).Take(required).ToArray();
                matches.Clear();
                matches.AddRange(sorted);
                return;
            }
            matches.Add(item);
            if (matches.Count >= required) break;
        }
    }
}
