namespace VoiceDive;

/// <summary>What to make of the things an app says it shows.</summary>
public static class Seeing
{
    /// <summary>Whether the text in the picture of a window has to be read too, because the app itself tells too little.
    /// A browser with many tabs and bookmarks names dozens of buttons along its top and nothing of the page, so the middle of the window counts as well.</summary>
    public static bool NeedsReading(IReadOnlyList<ScreenItem> items, Rect w)
    {
        if (items.Count(i => i.Kind != "文字") < 25) return true;
        var middle = new Rect(w.X + w.W * 0.2, w.Y + w.H * 0.3, w.W * 0.6, w.H * 0.7); return items.Count(i => middle.Contains(i.Center)) < 6;
    }
    /// <summary>The screen in words, for the slow brain, at most about this many characters. If not all of it fits, half of the room belongs to what there is to read, so that a hundred tabs do not push the page out.</summary>
    public static List<string> Words(IReadOnlyList<ScreenItem> items, int max)
    {
        var all = items.DistinctBy(i => i.Label).Select(i => (Text: i.Label, Read: i.Kind == "文字")).ToList(); int Size(bool read) => all.Where(x => x.Read == read).Sum(x => x.Text.Length + 1);
        int read = Size(true), rest = Size(false); if (read + rest <= max) return [.. all.Select(x => x.Text)];
        int forRead = Math.Max(max / 2, max - rest), forRest = Math.Max(max / 2, max - read); var o = new List<string>();
        foreach (var (text, r) in all) { ref int room = ref r ? ref forRead : ref forRest; if (room <= 0) continue; room -= text.Length + 1; o.Add(text); }
        return o;
    }
}
