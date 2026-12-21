using FormaCloset.Core;
using FormaCloset.Library;

namespace FormaCloset.Styling;

internal readonly record struct ClothingSource(LibPart Part, PartKey Family, string Shelf, string ShelfName);

/// <summary>Immutable view shared by the picker and MCP. Keys and mod folder names stay local.</summary>
internal sealed class ClothingIndex
{
    internal static readonly ClothingIndex Empty = new([]);
    internal Garment[] All { get; }
    internal readonly Dictionary<string, Garment> ById;
    internal readonly Dictionary<PartKey, Garment> ByKey;
    internal readonly Dictionary<string, Garment[]> Sets;
    internal readonly Dictionary<string, (string Name, int Count)> Shelves;

    internal PriorityCatalog Priorities { get; private init; }
    internal Garment[][] Duplicates { get; }
    internal ProblemItem[] Problems { get; private init; } = [];
    internal ClothingIndex(Garment[] all,IReadOnlyList<LibMod>? packages=null)
    {
        All = all;
        Duplicates = WardrobeReview.Duplicates(all);
        ById = all.ToDictionary(g => g.Id);
        ByKey = all.ToDictionary(g => g.Key);
        Sets = all.GroupBy(g => g.Key.Mod, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        Priorities = new(Sets,packages ?? []);
        Shelves = all.GroupBy(g => g.Shelf).OrderBy(g => g.First().ShelfName)
            .ToDictionary(g => g.Key, g => (g.First().ShelfName, g.Count()));
    }

    internal static bool IsGear(Socket kind) => kind is >= Socket.Head and <= Socket.Rings;

    // Enabling one option can activate other files in the same mod. Reject a mixed
    // package even if the chosen shelf is clothing. Reserve its possible slots for locks.
    internal static int Package(LibMod mod)
    {
        if (mod.Facts is not { Broken: false } facts || mod.Detection?.Problems.Count > 0 ||
            mod.Items?.Bodies.Count > 0 || mod.Items?.Customizations.Count > 0) return 0;
        var mask = 0;
        IEnumerable<Socket> Sockets()
        {
            foreach (var socket in facts.Codes.Keys) yield return socket;
            foreach (var socket in facts.DefaultSockets) yield return socket;
            foreach (var socket in facts.Files.Keys) yield return socket;
            foreach (var group in facts.Groups)
            {
                foreach (var socket in group.Sockets) yield return socket;
                foreach (var option in group.Options)
                    foreach (var socket in option.Sockets) yield return socket;
            }
            if (mod.Detection != null) foreach (var p in mod.Detection.Parts) yield return p.Socket;
        }
        foreach (var socket in Sockets())
        {
            if (socket == Socket.Other && facts.OnlyGearHelpers) continue;
            if (!IsGear(socket)) return 0;
            mask |= socket == Socket.Rings
                ? Slots.For(socket, PartBuilder.SlotIds(socket, facts, null)) : Slots.For(socket);
        }
        foreach (var name in facts.GearSlots)
        {
            if (Game.GearSlots.ByName(name) is not { } slot) return 0;
            mask |= Slots.For(slot.Socket, [slot.Id]);
        }
        return mask;
    }

    internal static ClothingIndex Build(IEnumerable<ClothingSource> rows, string body, int epoch, IReadOnlyList<LibMod>? mods = null)
    {
        var input = rows.ToArray();
        var list = new List<Garment>();
        var custom = new Dictionary<string, string>();
        foreach (var group in input.GroupBy(r => r.Part.Mod))
        {
            var mod = group.Key;
            var packageMask = Package(mod);
            if (packageMask == 0 || group.Any(r => !IsGear(r.Part.Key.Socket) || r.Part.Customize.Count != 0)) continue;
            var tags = mod.Facts!.Tags.Select(t => Words.Plain(t, 40)).Where(t => t.Length > 0 &&
                t.IndexOfAny(['\\', '/', ':']) < 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToArray();
            foreach (var row in group)
            {
                var p = row.Part;
                var slots = Slots.For(p.Key.Socket, p.SlotIds);
                if (!p.FitsMe || slots == 0 || p.Versions.Count == 0 || p.Versions.All(v => v.Id == 0)
                    || row.Shelf == Pieces.Hidden || Pieces.IsBodyPiece(row.Shelf) || Pieces.IsBodyPiece(p.Info.Piece)) continue;
                var shelf = row.Shelf;
                if (Pieces.IsUser(shelf))
                {
                    if (!custom.TryGetValue(shelf, out var userId)) custom[shelf] = userId = "shelf_" + (custom.Count + 1);
                    shelf = userId;
                }
                var fit = p.Info.Bodies.Count == 0 || body.Length == 0 ? FitHint.Unknown :
                    p.Info.Bodies.Contains(body, StringComparer.OrdinalIgnoreCase) ? FitHint.Matches : FitHint.Different;
                list.Add(new($"g{epoch:x}-{list.Count+1:x}", p.Key, row.Family, Words.Plain(p.Name, 112),
                    Words.Plain(mod.Author, 52), shelf, Words.Plain(row.ShelfName, 50), Words.Plain(p.Info.Kind, 48),
                    tags, fit, slots, packageMask | slots, mod.Facts.Stamp, p.VersionCount, mod.Since));
            }
        }
        var packages=mods ?? input.Select(r=>r.Part.Mod).Distinct().ToArray();
        return new ClothingIndex(list.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.SlotsMask).ToArray(),packages)
            { Problems = WardrobeReview.Problems(packages, input) };
    }

    internal bool IsSet(Garment item) => Sets.TryGetValue(item.Key.Mod, out var set) && set.Any(g => g.Family != item.Family);

    internal static bool Eligible(Garment item, StylePreferences p, int locks, string[] banned)
    {
        if ((item.PackageMask & locks) != 0 || p.Excluded.Contains(item.StorageKey)
            || item.Fit == FitHint.Different && !p.OtherFits) return false;
        foreach (var term in banned)
            if (item.Search.Contains(term, StringComparison.Ordinal) ||
                item.Label(p).Contains(term, StringComparison.OrdinalIgnoreCase) || item.Suggestions.Contains(term)) return false;
        return true;
    }

    internal ChoicePage Search(SearchFilter filter, StylePreferences p, int locks, bool assistant, int skip, int take)
    {
        var terms = Words.Terms(filter.Query);
        var banned = Words.Banned(p.Avoid);
        IEnumerable<Garment> result = All;
        if (filter.SameSet != "")
            result = ById.TryGetValue(filter.SameSet, out var chosen) ? Sets[chosen.Key.Mod] : [];
        result = result.Where(g =>
            (filter.Shelf.Length == 0 || g.Shelf == filter.Shelf) &&
            (filter.Slot == -1 || g.Fits(filter.Slot)) &&
            (filter.Color.Length == 0 || PreviewPalette.Matches(g.Colors,filter.Color)) &&
            (!filter.Favorites || g.Favorite(p)) && (!filter.Sets || IsSet(g)) &&
            (!filter.Excluded || p.Excluded.Contains(g.StorageKey)) &&
            (!assistant || Eligible(g, p, locks, banned)) &&
            terms.All(t => g.Matches(t,p,!assistant || filter.Visual)));
        if (filter.Similar.Length!=0)
        {
            if (assistant && !filter.Visual || !ById.TryGetValue(filter.Similar,out var target) ||
                assistant && !Eligible(target,p,locks,banned))return new([],0);
            result=result.Where(g=>g.Family!=target.Family && (g.Shelf==target.Shelf || (g.SlotsMask & target.SlotsMask)!=0))
                .OrderByDescending(g=>VisualSignature.Similarity(target,g)).ThenBy(g=>g.Name);
        }
        else if (filter.Newest) result = result.OrderByDescending(g => g.Added);
        else if (assistant) result = result.OrderByDescending(g => StyleMemory.Affinity(g,p) + (g.Favorite(p) ? 5 : 0))
            .ThenByDescending(g => g.Fit == FitHint.Matches);
        var matches = result.ToArray();
        return new(matches.Skip(skip).Take(take).ToArray(), matches.Length);
    }

    internal string? Validate(IReadOnlyList<Pick> pieces, StylePreferences prefs, int locks, bool assistant = true)
    {
        if (pieces.Count is < 1 or > 10) return "item_count";
        var banned = Words.Banned(prefs.Avoid);
        var used = 0;
        var families = new HashSet<PartKey>();
        foreach (var pick in pieces)
        {
            if (!ByKey.TryGetValue(pick.Key, out var item)) return "unavailable_item";
            if (!item.Fits(pick.Slot)) return "invalid_slot";
            var bit = Slots.Bit(pick.Slot);
            if ((item.PackageMask & locks) != 0) return "locked_slot";
            if ((used & bit) != 0) return "slot_conflict";
            if (!families.Add(item.Family)) return "duplicate_garment";
            if (assistant && !Eligible(item, prefs, locks, banned)) return "excluded_item";
            used |= bit;
        }
        return null;
    }

    internal int FreeSlot(Garment item, IEnumerable<Pick> existing, int preferred = -1)
    {
        var taken = existing.Aggregate(0, (mask, p) => mask | Slots.Bit(p.Slot));
        return item.Fits(preferred) && (taken & Slots.Bit(preferred)) == 0 ? preferred :
            Slots.All(item.SlotsMask & ~taken).FirstOrDefault(-1);
    }
}
