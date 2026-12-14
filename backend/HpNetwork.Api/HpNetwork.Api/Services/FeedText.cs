namespace HpNetwork.Api.Services;

internal static class FeedText
{
    // Count Unicode scalars, without allocating a string per character.
    internal static string Preview(ReadOnlySpan<char> text, int limit)
    {
        var length = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (limit-- == 0) break;
            length += rune.Utf16SequenceLength;
        }
        return text[..length].ToString();
    }
}
