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
    public PrioritySettings Priorities { get; set; } = new();
    public int ReviewLimit { get; set; } = 3;
    public bool LearnSetups { get; set; } = true;
    public List<WorkingSetup> Working { get; set; } = new();
    public bool LearnStyle { get; set; } = true;
    public Dictionary<string,StyleVote> Preferences { get; set; } = new();
    public List<OutfitRule> Rules { get; set; } = new();
    public bool SuggestRules { get; set; } = true;
    public List<SavedOutfit> Saved { get; set; } = new();
    // Permissions, session, locks, board and try-ons are intentionally transient.

    internal bool Rename(string before,string after)
    {
        if (string.IsNullOrEmpty(before) || string.IsNullOrEmpty(after) || before == after) return false;
        bool changed = Priorities.Rename(before,after);
        foreach(var look in Saved)
            if(look.Priorities?.Remove(before,out var rule)==true){look.Priorities.TryAdd(after,rule);changed=true;}
        foreach (var socket in Enum.GetValues<Socket>().Where(ClothingIndex.IsGear))
        {
            string oldKey = new PartKey(before,socket).ToString();
            string newKey = new PartKey(after,socket).ToString();
            for(int i=0;i<Working.Count;i++)
                if(Working[i].Part==oldKey){Working[i]=Working[i] with {Part=newKey};changed=true;}
            if (Preferences.Remove(oldKey,out var vote)) { Preferences.TryAdd(newKey,vote); changed = true; }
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
    public Guid Id { get; set; } = Guid.NewGuid();
    public Dictionary<int,GarmentIdentity> Identity { get; set; } = new();

    internal void Describe(ClothingIndex index)
    {
        foreach(var (slot,value) in Pieces)
            if(PartKey.TryParse(value,out var key) && index.ByKey.TryGetValue(key,out var garment))
                Identity[slot]=GarmentIdentity.From(garment);
    }

    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    public Dictionary<int, string> Pieces { get; set; } = new();
    public Dictionary<int,ulong> BaseItems { get; set; } = new();
    public Dictionary<string, Dictionary<string,string[]>> Options { get; set; } = new();
    public Dictionary<string,PriorityRule> Priorities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int,DyePair> Dyes { get; set; } = new();
    public string Collection { get; set; } = "";
    public LinkedShape? Shape { get; set; }
    public OutfitFit Fit { get; set; }
    public string Angle { get; set; } = "current";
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
    internal VisualSignature Vision { get; set; } = VisualSignature.Empty;
    internal Swatch[] Colors { get; set; } = [];
    internal string[] Suggestions { get; } = WardrobeReview.Suggest(Name, Kind, Tags);
    internal bool Matches(string term, StylePreferences p, bool visual=false) => visual && Vision.Tags.Any(t=>t==term || VisualSignature.Label(t).Equals(term,StringComparison.OrdinalIgnoreCase)) || Search.Contains(term, StringComparison.Ordinal) ||
        Label(p).Contains(term, StringComparison.OrdinalIgnoreCase) || Suggestions.Contains(term);
    internal string Search { get; } = string.Join(' ', Name, Author, ShelfName, Kind, Shelf, string.Join(' ', Tags)).ToLowerInvariant();
    internal bool Fits(int slot) => (SlotsMask & Slots.Bit(slot)) != 0;
    internal bool Favorite(StylePreferences p) => p.Favorites.Contains(StorageKey);
    internal string Label(StylePreferences p) => p.Labels.GetValueOrDefault(StorageKey) ?? "";
}

internal readonly record struct Pick(PartKey Key, int Slot);
internal sealed record Ensemble(string Title, string Reason, Pick[] Pieces)
{
    internal Dictionary<int,ulong> BaseItems { get; init; } = new();
    internal Dictionary<string,PriorityRule> Priorities { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<int,DyePair> Dyes { get; init; } = new();
    internal LinkedShape? Shape { get; init; }
    internal OutfitFit Fit { get; init; }
    internal bool RequiresForma=>Shape!=null || Fit!=default;
    internal string Angle { get; init; } = "current";
    internal string Collection { get; init; } = "";
    // Explicit overrides only. All other groups follow the player's current settings.
    internal Dictionary<string, Dictionary<string,string[]>> Options { get; init; } = new();
    // Two cards may use the same pieces but wear different versions, colors
    // or shapes. Names and collections are labels, not changes to equipment.
    internal bool SameSetup(Ensemble other)
    {
        if (ReferenceEquals(this,other)) return true;
        if (Pieces.Length!=other.Pieces.Length || !Pieces.All(other.Pieces.Contains) ||
            Priorities.Count!=other.Priorities.Count || Priorities.Any(k=>other.Priorities.GetValueOrDefault(k.Key)!=k.Value) ||
            Fit!=other.Fit || Shape?.Id!=other.Shape?.Id || Shape?.Revision!=other.Shape?.Revision ||
            BaseItems.Count!=other.BaseItems.Count || Dyes.Count!=other.Dyes.Count || Options.Count!=other.Options.Count ||
            !BaseItems.All(k=>other.BaseItems.TryGetValue(k.Key,out var value) && value==k.Value) ||
            !Dyes.All(k=>other.Dyes.TryGetValue(k.Key,out var value) && value==k.Value)) return false;
        foreach (var (mod,groups) in Options)
        {
            if (!other.Options.TryGetValue(mod,out var current) || current.Count!=groups.Count) return false;
            foreach (var (group,values) in groups)
                if (!current.TryGetValue(group,out var on) || on.Length!=values.Length || !on.All(values.Contains)) return false;
        }
        return true;
    }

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

    internal Ensemble WithPieces(IEnumerable<Pick> next)
    {
        var picks = next.OrderBy(p=>p.Slot).ToArray();
        var same = picks.Where(Pieces.Contains).Select(p=>p.Slot).ToHashSet();
        return this with
        {
            Pieces=picks,
            Priorities=Priorities.Where(k=>picks.Any(p=>p.Key.Mod==k.Key)).ToDictionary(StringComparer.OrdinalIgnoreCase),
            BaseItems=BaseItems.Where(k=>same.Contains(k.Key)).ToDictionary(),
            Dyes=Dyes.Where(k=>same.Contains(k.Key)).ToDictionary(),
            Options=Options.Where(k=>picks.Any(p=>p.Key.Mod==k.Key)).ToDictionary()
        };
    }

    internal SavedOutfit Save() => new()
    {
        Priorities=Priorities.Where(k=>Pieces.Any(p=>p.Key.Mod==k.Key)).ToDictionary(StringComparer.OrdinalIgnoreCase),
        Name = Title,
        Note = Reason, Shape = Shape, Collection = Collection, Angle=Angle, Fit=Fit,
        Dyes = Dyes.Where(k => Pieces.Any(p => p.Slot == k.Key)).ToDictionary(),
        BaseItems = BaseItems.Where(k => Pieces.Any(p => p.Slot == k.Key)).ToDictionary(),
        Options = Options.Where(k => Pieces.Any(p => p.Key.Mod == k.Key))
            .ToDictionary(k => k.Key, k => k.Value.ToDictionary(g => g.Key, g => g.Value.ToArray())),
        Pieces = Pieces.ToDictionary(p => p.Slot, p => p.Key.ToString())
    };
    internal static Ensemble? Restore(SavedOutfit? saved)
    {
        if (saved?.Pieces is not { Count: >= 1 and <= 10 }) return null;
        if (!saved.Fit.Valid || saved.Options?.Any(m=>m.Value==null || m.Value.Any(g=>g.Value==null || g.Value.Any(v=>v==null)))==true ||
            saved.Shape is { } shape && (shape.Id==Guid.Empty || shape.Revision<1 || string.IsNullOrWhiteSpace(shape.Name))) return null;
        var list = new List<Pick>();
        foreach (var (slot, text) in saved.Pieces.OrderBy(p => p.Key))
        {
            if (Slots.Bit(slot) == 0 || !PartKey.TryParse(text, out var key) || key.ToString() != text) return null;
            list.Add(new(key, slot));
        }
        if(saved.Priorities is { } orders && !PriorityPlanner.ValidRules(orders,list))return null;
        return new(saved.Name ?? "", saved.Note ?? "", list.ToArray())
            { Priorities=new(saved.Priorities??new(),StringComparer.OrdinalIgnoreCase),
                Options = saved.Options ?? new(), BaseItems = saved.BaseItems ?? new(),
                Dyes = saved.Dyes ?? new(), Shape = saved.Shape, Collection = saved.Collection ?? "",
                Fit=saved.Fit, Angle = Lookbook.Angle(saved.Angle) ? saved.Angle : "current" };
    }
}

internal sealed record WornItem(int Slot, PartKey? Key, string Name, bool Tried);
internal sealed record ChoicePage(Garment[] Results, int Total);
internal sealed record SearchFilter(string Query = "", string Shelf = "", int Slot = -1, bool Favorites = false,
    bool Sets = false, bool Excluded = false, bool Newest = false, string SameSet = "", string Color = "", string Similar = "", bool Visual = false);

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
