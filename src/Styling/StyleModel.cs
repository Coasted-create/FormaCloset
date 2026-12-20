using FormaCloset.Core;
using FormaCloset.Game;

namespace FormaCloset.Styling;

[Serializable]
public sealed class StylePreferences
{
    public bool StartedWithShelves { get; set; }
    public string Brief { get; set; } = "";
    public string Avoid { get; set; } = "";
    public bool OtherFits { get; set; }
    public int Accent { get; set; } = 0x60DCCC;
    public HashSet<string> Favorites { get; set; } = new();
    public HashSet<string> Excluded { get; set; } = new();
    public Dictionary<string, string> Labels { get; set; } = new();
    public List<SavedOutfit> Saved { get; set; } = new();
    // Permissions, session, locks, board and try-ons are intentionally transient.

    internal bool Rename(string before,string after)
    {
        if (string.IsNullOrEmpty(before) || string.IsNullOrEmpty(after) || before == after) return false;
        bool changed = false;
        foreach (var socket in Enum.GetValues<Socket>().Where(ClothingIndex.IsGear))
        {
            string oldKey = new PartKey(before,socket).ToString();
            string newKey = new PartKey(after,socket).ToString();
            if (Favorites.Remove(oldKey)) { Favorites.Add(newKey); changed = true; }
            if (Excluded.Remove(oldKey)) { Excluded.Add(newKey); changed = true; }
            if (Labels.Remove(oldKey,out var label)) { Labels.TryAdd(newKey,label); changed = true; }
            foreach (var outfit in Saved)
            {
                if (outfit.Options.Remove(before, out var settings))
                {
                    outfit.Options.TryAdd(after, settings);
                    changed = true;
                }
                foreach (var slot in outfit.Pieces.Where(p => p.Value == oldKey).Select(p => p.Key).ToArray())
                {
                    outfit.Pieces[slot] = newKey;
                    changed = true;
                }
            }
        }
        return changed;
    }
}

[Serializable]
public sealed class SavedOutfit
{
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    public Dictionary<int, string> Pieces { get; set; } = new();
    public Dictionary<int,ulong> BaseItems { get; set; } = new();
    public Dictionary<string, Dictionary<string,string[]>> Options { get; set; } = new();
    public DateTime MadeUtc { get; set; } = DateTime.UtcNow;
}

internal static class Slots
{
    internal static readonly string[] Names = ["head","body","hands","legs","feet","ears","neck","wrists","right_ring","left_ring"];
    private static readonly string[] English = ["Head","Body","Hands","Legs","Feet","Earrings","Neck","Wrists","Right ring","Left ring"];
    private static readonly string[] German = ["Kopf","Oberteil","Hände","Beine","Füße","Ohrringe","Hals","Arme","Ring rechts","Ring links"];
    internal static string Label(int index) => (Loc.Language == "de" ? German : English)[index];
    internal static int Of(string id) => Array.IndexOf(Names, id);
    internal static int Bit(int index) => index is >= 0 and < 10 ? 1 << index : 0;
    internal static IEnumerable<int> All(int mask)
    {
        for (int i = 0; i < 10; ++i)
            if ((mask & Bit(i)) != 0) yield return i;
    }
    internal static int For(Socket socket) => socket switch
    {
        Socket.Rings => 768,
        >= Socket.Head and <= Socket.Wrists => Bit((int)socket - 1),
        _ => 0
    };
    internal static int For(Socket socket, IReadOnlyList<byte> ids)
    {
        int mask = 0;
        for (var i = 0; i < GearSlots.Worn.Length; ++i)
            if (GearSlots.Worn[i].Socket == socket && ids.Contains(GearSlots.Worn[i].Id)) mask |= Bit(i);
        return mask;
    }
}

internal enum FitHint { Unknown, Matches, Different }

/// <summary>One technical wear route. Multiple routes for the same garment share a family.</summary>
internal sealed record Garment(string Id, PartKey Key, PartKey Family, string Name, string Author,
    string Shelf, string ShelfName, string Kind, string[] Tags, FitHint Fit, int SlotsMask, int PackageMask,
    string Fingerprint, int VersionCount, DateTime Added)
{
    internal string StorageKey { get; } = Key.ToString();
    // Framework-thread display metadata. Not part of wardrobe permissions or the saved outfit.
    internal Swatch[] Colors { get; set; } = [];
    internal string Search { get; } = string.Join(' ', Name, Author, ShelfName, Kind, Shelf, string.Join(' ', Tags)).ToLowerInvariant();
    internal bool Fits(int slot) => (SlotsMask & Slots.Bit(slot)) != 0;
    internal bool Favorite(StylePreferences p) => p.Favorites.Contains(StorageKey);
    internal string Label(StylePreferences p) => p.Labels.GetValueOrDefault(StorageKey) ?? "";
}

internal readonly record struct Pick(PartKey Key, int Slot);
internal sealed record Ensemble(string Title, string Reason, Pick[] Pieces)
{
    internal Dictionary<int,ulong> BaseItems { get; init; } = new();
    // Explicit overrides only. All other groups follow the player's current settings.
    internal Dictionary<string, Dictionary<string,string[]>> Options { get; init; } = new();
    internal Ensemble WithOption(string mod, string group, string[]? values)
    {
        var changes = new Dictionary<string, Dictionary<string,string[]>>(Options);
        var groups = new Dictionary<string,string[]>(changes.GetValueOrDefault(mod) ?? new());
        if (values == null) groups.Remove(group);
        else groups[group] = values.ToArray();
        if (groups.Count == 0) changes.Remove(mod);
        else changes[mod] = groups;
        return this with { Options = changes };
    }

    internal SavedOutfit Save() => new()
    {
        Name = Title,
        Note = Reason,
        BaseItems = BaseItems.Where(k => Pieces.Any(p => p.Slot == k.Key)).ToDictionary(),
        Options = Options.Where(k => Pieces.Any(p => p.Key.Mod == k.Key))
            .ToDictionary(k => k.Key, k => k.Value.ToDictionary(g => g.Key, g => g.Value.ToArray())),
        Pieces = Pieces.ToDictionary(p => p.Slot, p => p.Key.ToString())
    };
    internal static Ensemble? Restore(SavedOutfit? saved)
    {
        if (saved?.Pieces is not { Count: >= 1 and <= 10 }) return null;
        var list = new List<Pick>();
        foreach (var (slot, text) in saved.Pieces.OrderBy(p => p.Key))
        {
            if (Slots.Bit(slot) == 0 || !PartKey.TryParse(text, out var key) || key.ToString() != text) return null;
            list.Add(new(key, slot));
        }
        return new(saved.Name ?? "", saved.Note ?? "", list.ToArray())
            { Options = saved.Options ?? new(), BaseItems = saved.BaseItems ?? new() };
    }
}

internal sealed record WornItem(int Slot, PartKey? Key, string Name, bool Tried);
internal sealed record ChoicePage(Garment[] Results, int Total);
internal sealed record SearchFilter(string Query = "", string Shelf = "", int Slot = -1, bool Favorites = false,
    bool Sets = false, bool Excluded = false, bool Newest = false, string SameSet = "", string Color = "");

internal static class Words
{
    internal static string Plain(string? text, int limit)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        text = text.Trim();
        if (text.Length > limit) text = text[..(char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit)];
        return string.Concat(text.Select(c => char.IsControl(c) || c is '\u202A' or '\u202B' or '\u202C' or '\u202D'
            or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u2069' ? ' ' : c)).Replace("##", "# ");
    }

    internal static string[] Terms(string? text) => (text ?? "").ToLowerInvariant()
        .Split([' ', ',', ';', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Take(20).Distinct().ToArray();
    internal static string[] Banned(string? text) => (text ?? "").ToLowerInvariant()
        .Split([',',';','\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(32).ToArray();
}
