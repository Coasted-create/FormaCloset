using FormaCloset.Core;
using FormaCloset.Library;
using FormaCloset.Styling;

namespace FormaCloset.Closet;

public sealed partial class ClosetSession
{
    // One snapshot of the placed parts. Reuse the detector's notion of a family so that
    // tights offered in legs and earrings cannot be worn twice by one proposal.
    internal ClothingSource[] StudioClothing()
    {
        Sync();
        var rows = new List<ClothingSource>(_byKey.Count);
        foreach (var part in _byKey.Values)
        {
            if (!ClothingIndex.IsGear(part.Key.Socket)) continue;
            var shelf = NaturalShelf(part);
            rows.Add(new(part, LeadOf(part.Key), shelf, ShelfName(shelf)));
        }
        return rows.ToArray();
    }

    private bool _studioKeep;
    internal bool CanUndoStudio(Guid id) => CanUndo && _undo[^1].Step == id;
    internal Guid? KeepStudio(string title)
    {
        _studioKeep = true;
        try { KeepNamed(title); return _resolving?.Step; }
        finally { _studioKeep = false; }
    }

    internal bool StudioMatches(Ensemble outfit) => _tries.Count == outfit.Pieces.Length &&
        !_colourTrying && _lookTry == null && _moving == null && _newLookWalk?.Active != true &&
        outfit.Pieces.All(p => _tries.Any(t => t.Key == p.Key && !t.Nothing && t.Hand == StudioHand(p)));

    private static Hands StudioHand(Pick pick) => pick.Slot switch
    {
        8 => Hands.Right, 9 => Hands.Left, _ => Hands.Both
    };

    // Penumbra groups are shared by all parts in a package. IMC toggles and material
    // groups can control a top without supplying a model for the selected slot.
    private static IEnumerable<GroupInfo> StudioGroups(LibMod mod) => mod.Groups
        .Where(g => g.Name.Length != 0 && g.Options.Count > 0 &&
            g.Options.Select(o => o.Name).Distinct().Count() == g.Options.Count)
        .GroupBy(g => g.Name).Where(g => g.Count() == 1).Select(g => g.First());

    internal OptionChip[] StudioOptions(PartKey key)
    {
        if (!_byKey.TryGetValue(key,out var part)) return [];
        var current = _tries.FirstOrDefault(t=>t.Key.Mod==key.Mod && !t.Nothing) is { } preview
            ? RequestOptions(preview) ?? OptionsNow(key.Mod) : OptionsNow(key.Mod);
        return StudioGroups(part.Mod).Select(g => new OptionChip
        {
            Group = g.Name, Multi = g.Multi, Fits = IsFit(g), Choices = g.Options.Select(o => o.Name).ToArray(),
            On = current.TryGetValue(g.Name,out var on) ? on : g.DefaultChoice()
        }).ToArray();
    }

    private bool ApplyStudioOptions(Ensemble outfit, TryEntry[] entries)
    {
        foreach (var group in entries.GroupBy(t => t.Key.Mod))
        {
            if (!outfit.Options.TryGetValue(group.Key, out var changes)) continue;
            if (changes == null) return false;
            var available = StudioGroups(_byKey[group.First().Key].Mod).ToDictionary(g => g.Name);
            // Start fresh even when switching from a preview of the same mod.
            var settings = Copy(HandOver(group.Key) ?? CurrentOptions(group.Key));
            foreach (var (name, values) in changes)
            {
                if (!available.TryGetValue(name,out var definition) || values == null ||
                    (!definition.Multi && values.Length != 1) || values.Distinct().Count() != values.Length ||
                    values.Any(v => !definition.Options.Any(o => o.Name == v))) return false;
                settings[name] = values.ToList();
            }
            foreach (var entry in group) entry.Options = settings;
        }
        return true;
    }

    internal int DefaultVersion(LibPart part) =>
        Math.Clamp(_data.Versions.GetValueOrDefault(part.KeyText),0,Math.Max(0,part.Versions.Count-1));

    private int StudioVersion(Ensemble outfit, Pick pick, LibPart part)
    {
        if (!outfit.BaseItems.TryGetValue(pick.Slot,out var item)) return DefaultVersion(part);
        for (int i=0;i<part.Versions.Count;i++)
            if (part.Versions[i].Id == item) return i;
        return -1;
    }

    internal bool StudioValid(Ensemble outfit, ClothingIndex snapshot, int locks)
    {
        foreach (var p in outfit.Pieces)
        {
            if (!snapshot.ByKey.TryGetValue(p.Key, out var item) || PartOf(p.Key) is not { FitsMe: true } now
                || !_byKey.TryGetValue(p.Key, out var placed) || !ReferenceEquals(placed, now)
                || now.Mod.Facts?.Stamp != item.Fingerprint || LeadOf(p.Key) != item.Family
                || NaturalShelf(now) == Pieces.Hidden || now.Customize.Count != 0
                || !ClothingIndex.IsGear(now.Key.Socket) ||
                (Slots.For(p.Key.Socket, now.SlotIds) & Slots.Bit(p.Slot)) == 0 || !item.Fits(p.Slot)
                || now.Versions.Count == 0)
                return false;
            int version = StudioVersion(outfit,p,now);
            if (version < 0 || now.Versions[version].Id == 0) return false;
            int package = ClothingIndex.Package(now.Mod);
            if (package == 0 || (package & locks) != 0) return false;
        }
        return outfit.Pieces.Length > 0;
    }

    // Selected equipment and its two game stain channels. No character or material overrides.
    internal bool StudioTry(Ensemble outfit, ClothingIndex snapshot, int locks, Ensemble? prior,
        Action<IReadOnlyList<TryRequest>> dispatch)
    {
        Sync();
        if (_colourTrying || _lookTry != null || _moving != null || _newLookWalk?.Active == true || _resolving != null ||
            _wardrobe.Busy || (_tries.Count != 0 && (prior == null || !StudioMatches(prior))) ||
            !StudioValid(outfit, snapshot, locks)) return false;
        var entries = outfit.Pieces.Select(p => new TryEntry
        {
            Key = p.Key,
            Hand = StudioHand(p),
            StudioDyes = outfit.Dyes.GetValueOrDefault(p.Slot),
            StudioShape = outfit.Shape,
            Version = StudioVersion(outfit,p,_byKey[p.Key])
        }).ToArray();
        if (!ApplyStudioOptions(outfit,entries)) return false;
        _tries.Clear();
        _tries.AddRange(entries);
        _nextMove = null;
        _lookCharacter = null;
        _wardrobe.WithCharacter(null);
        var requests = entries.Select(t => Request(t) with { Options = RequestOptions(t) }).ToArray();
        dispatch(requests);
        _tryPending = true;
        Changed();
        return true;
    }
}
