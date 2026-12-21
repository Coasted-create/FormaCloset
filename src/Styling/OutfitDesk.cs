using FormaCloset.Core;

namespace FormaCloset.Styling;

internal interface IOutfitRoom
{
    Connection.FormaBridge? Forma => null;
    IReadOnlyList<GameDye> Dyes => [];
    ItemRules Rules(ulong id) => default;
    string Body => "";
    bool WearingFit=>false;
    void ReleaseFit() { }
    DressContext Context => default;
    string? Mismatch(int slot) => null;
    string? Observed(int slot)=>null;
    PriorityPlan? Priorities(PriorityInput input)=>PriorityPlanner.Build(input,_=>default);
    PriorityBatch? ReviewRange()=>null;
    bool Normalize(PriorityBatch batch)=>false;
    string Presence(int slot) => Mismatch(slot)??"unknown";
    Task<PoseFinding[]>? Scan(Ensemble outfit,CancellationToken token)=>null;
    bool Ready { get; }
    string Problem { get; }
    bool Busy { get; }
    bool Trying { get; }
    bool CanUndo { get; }
    string Status { get; }
    bool Failed { get; }
    string? Try(Ensemble outfit, ClothingIndex snapshot, int locks);
    void Restore();
    bool Keep();
    void Undo();
    void Rescan();
    void Language(string code);
    void Save();
    GarmentPhoto? Photo(PartKey key);
    OptionChip[] Options(PartKey key);
    (IReadOnlyList<Library.ItemChoice> Items, int Default) BaseItems(PartKey key);
    bool OpenMod(PartKey key);
}

internal enum Origin { Local, Assistant, Saved, Previous, History }

/// <summary>One source of truth for the window and both assistants. MCP can never invoke Keep, Undo or file operations.</summary>
internal sealed partial class OutfitDesk(StylePreferences prefs, IOutfitRoom room)
{
    internal StylePreferences Preferences { get; } = prefs;
    internal Lookbook? Photos { get; init; }
    internal SuggestionHistory History { get; init; } = new();
    internal IOutfitRoom Room { get; } = room;
    internal ClothingIndex Index { get; private set; } = ClothingIndex.Empty;
    internal long Revision { get; private set; } = 1;
    internal int Locks { get; private set; }
    internal int ColorVersion { get; private set; }
    internal bool ReadingColors { get; set; }
    internal void PaletteChanged() => ++ColorVersion;
    internal List<Pick> Draft { get; } = [];
    private Ensemble? _draftBase;
    internal Ensemble? DraftLook => _draftBase;
    internal Ensemble? DraftTarget()
    {
        if (Draft.Count==0) return Preview;
        if (Preview is { } p && p.Pieces.Length==Draft.Count && p.Pieces.All(Draft.Contains) &&
            (_draftBase==null || _draftBase.SameSetup(p) || _draftBase.SameSetup(PreviewSettings!))) return p;
        return _draftBase;
    }

    internal bool CanKeepTarget(Ensemble? target) =>
        target!=null && CanKeep && (ReferenceEquals(target,Preview) || target.SameSetup(PreviewSettings!));
    internal string? EditDraft(Ensemble outfit)
    {
        if (LoadDraft(outfit.Pieces) is { } why) return why;
        _draftBase = ReferenceEquals(outfit,Preview) ? PreviewSettings : outfit;
        return null;
    }
    internal WornItem[] Worn { get; private set; } = [];
    internal Ensemble[] Board { get; private set; } = [];
    internal int BoardId { get; private set; }
    internal Origin Source { get; private set; }
    internal int Selected { get; private set; }
    internal Ensemble? Selection => Board.ElementAtOrDefault(Selected);
    internal Ensemble? Preview { get; private set; }
    private Ensemble? _edited;
    internal Ensemble? PreviewSettings => Preview == null ? null : _edited ?? Preview;
    internal bool ContinueFit { get; set; }
    internal bool RemotePreview { get; private set; }
    internal string? Error { get; private set; }
    internal bool OutputIsNew { get; set; }
    internal string? Notice { get; set; }
    internal bool IsLocked(int slot) => (Locks & Slots.Bit(slot)) != 0;
    internal bool HasPreview => Preview != null || Room.Trying;
    internal Action? BoardArrived { get; set; }
    internal void Changed(bool persist = false)
    {
        ++Revision;
        if (_scanLook!=null && (!ReferenceEquals(_scanLook,PreviewSettings) || !ReferenceEquals(_scanIndex,Index)))CancelScan();
        if (persist) Room.Save();
    }
    internal string? Problem(string? error)
    {
        Error = error;
        Notice = null;
        return error;
    }
    internal void Replace(ClothingIndex next)
    {
        if (ReferenceEquals(next, Index)) return;
        var old = Index;
        bool StillHere(Ensemble outfit) => outfit.Pieces.All(p =>
            old.ByKey.TryGetValue(p.Key,out var a) && next.ByKey.TryGetValue(p.Key,out var b) &&
            a.Fingerprint == b.Fingerprint && a.Family == b.Family && a.Fit == b.Fit && a.PackageMask == b.PackageMask && b.Fits(p.Slot));
        Index = next;
        if (Preview != null && !StillHere(Preview)) Revert();
        if (Board.Any(look => !StillHere(look))) ClearBoard();
        Changed();
    }

    internal void Sync(WornItem[]? worn)
    {
        if (worn != null && !Worn.SequenceEqual(worn))
        {
            Worn = worn;
            Changed();
        }
        if (Preview != null && !Room.Trying && !Room.Busy)
        {
            Preview = null;
            RemotePreview = false;
            if (Room.Failed) Problem("preview_failed");
            Changed();
        }
    }

    internal void Close()
    {
        CancelScan();
        if (Preview != null) Revert();
        RemotePreview = false;
        Problem(null);
    }

    internal void ResetActor()
    {
        Close();
        Draft.Clear();
        _draftBase = null;
        ClearBoard();
        Worn = [];
        Locks = 0;
        Index = ClothingIndex.Empty;
        Changed();
    }

    internal void ToggleLock(int slot)
    {
        if (Slots.Bit(slot) == 0 || HasPreview) return;
        var locking = !IsLocked(slot);
        if (locking && Draft.Any(p => Index.ByKey.TryGetValue(p.Key, out var item) &&
            (item.PackageMask & Slots.Bit(slot)) != 0)) { Problem("draft_overlaps_lock"); return; }
        Locks ^= Slots.Bit(slot);
        Problem(null);
        Changed();
    }

    internal void Favorite(Garment garment)
    {
        if (!Preferences.Favorites.Remove(garment.StorageKey)) Preferences.Favorites.Add(garment.StorageKey);
        Changed(true);
    }

    internal void Exclude(Garment garment)
    {
        if (!Preferences.Excluded.Remove(garment.StorageKey)) Preferences.Excluded.Add(garment.StorageKey);
        if (RemotePreview) Revert();
        Changed(true);
    }

    internal void SetLabel(Garment garment, string label)
    {
        label = Words.Plain(label, 96);
        if (label.Length == 0) Preferences.Labels.Remove(garment.StorageKey);
        else Preferences.Labels[garment.StorageKey] = label;
        Changed(true);
    }

    internal string? Add(Garment garment, int preferred = -1, bool replace = false)
    {
        if (!Index.ByKey.TryGetValue(garment.Key, out var current) || current.Id != garment.Id) return Problem("unavailable_item");
        var other = Draft.Where(t => t.Key != garment.Key).ToList();
        var slot = Index.FreeSlot(garment, other, preferred);
        if (garment.Fits(preferred) && replace) slot = preferred;
        if (slot < 0 && replace) slot = Slots.All(garment.SlotsMask).FirstOrDefault(-1);
        if (slot < 0) return Problem("slot_conflict");
        if (replace) other.RemoveAll(t => t.Slot == slot || Index.ByKey.GetValueOrDefault(t.Key)?.Family == garment.Family);
        other.Add(new(garment.Key, slot));
        return LoadDraft(other);
    }

    internal string? LoadDraft(IReadOnlyList<Pick> picks)
    {
        if (picks.Count > 0 && Index.Validate(picks, Preferences, Locks, false) is { } why) return Problem(why);
        var sorted = picks.OrderBy(p => p.Slot).ToArray();
        var retained = Draft.Intersect(sorted).ToArray();
        Draft.Clear();
        Draft.AddRange(sorted);
        _draftBase = sorted.Length == 0 ? null : _draftBase?.WithPieces(sorted);
        if(sorted.Length>0 && Preferences.Working.Count!=0)
        {
            var draft=_draftBase??new Ensemble(Loc.Language=="de"?"Mein Outfit":"My outfit","",sorted);
            var configured=WithDefaults(draft,retained);
            if(!ReferenceEquals(draft,configured))_draftBase=configured;
        }
        Problem(null);
        Changed();
        return null;
    }

    internal string? AddSet(Garment focus, int preferred)
    {
        // Build a new draft locally and commit only after all conflicts have been checked.
        if (!Index.ById.ContainsKey(focus.Id) || !Index.Sets.TryGetValue(focus.Key.Mod,out var set))
            return Problem("unavailable_item");
        var picks = new List<Pick>(Draft);
        foreach (var item in set.OrderByDescending(g => g.Key == focus.Key))
        {
            if ((item.PackageMask & Locks) != 0) return Problem("locked_slot");
            if (picks.Any(p => Index.ByKey.GetValueOrDefault(p.Key)?.Family == item.Family)) continue;
            int slot = Index.FreeSlot(item, picks, item.Key == focus.Key ? preferred : -1);
            if (slot < 0) return Problem("slot_conflict");
            picks.Add(new Pick(item.Key, slot));
        }
        return LoadDraft(picks);
    }

    internal void Remove(int slot)
    {
        Draft.RemoveAll(t => t.Slot == slot);
        _draftBase = Draft.Count == 0 ? null : _draftBase?.WithPieces(Draft);
        Problem(null);
        Changed();
    }

    internal void ClearBoard()
    {
        Board = [];
        Selected = 0;
        ++BoardId;
        OutputIsNew = false;
        Changed();
    }

    internal const int MaxSuggestions=15;
    internal int MixCount=3;
    internal string? Present(Ensemble[] looks, Origin origin,bool useDefaults=true)
    {
        if (looks.Length is < 1 or > MaxSuggestions) return Problem("no_combinations");
        foreach (var look in looks)
        {
            if (Index.Validate(look.Pieces, Preferences, Locks, origin is Origin.Assistant or Origin.Local) is { } why) return Problem(why);
            if (origin == Origin.Assistant && Draft.Any(p => !look.Pieces.Contains(p))) return Problem("missing_draft_piece");
        }
        if (useDefaults && origin is (Origin.Local or Origin.Assistant) && Preferences.Working.Count!=0)
            looks=looks.Select(WithDefaults).ToArray();
        for (var i=1;i<looks.Length;++i)
            if (looks.Take(i).Any(looks[i].SameSetup)) return Problem("duplicate_outfit");
        if (origin is Origin.Assistant or Origin.Local) History.Record(looks,Index);
        Board = looks;
        Source = origin;
        Selected = 0;
        ++BoardId;
        Problem(null);
        OutputIsNew = origin == Origin.Assistant;
        Changed();
        BoardArrived?.Invoke();
        return null;
    }

    internal string? Shuffle(string terms, Garment? anchor=null) => Present(Ideas(terms,Random.Shared.Next(),true,Intent,anchor,MixCount),Origin.Local);

    internal void Select(int index)
    {
        if (index < 0 || index >= Board.Length || Selected == index) return;
        Selected = index;
        Problem(null);
        Changed();
    }

    internal string? Try(Ensemble look, bool remote = false)
    {
        if (Room.Busy) return Problem("busy");
        if (!Room.Ready || Room.Problem != "") return Problem("unavailable");
        if (Room.Trying && Preview == null || remote && Preview != null && !RemotePreview) return Problem("manual_preview_active");
        if (remote && (Source != Origin.Assistant || !Board.Contains(look))) return Problem("stale_board");
        if (remote && Draft.Any(p => !look.Pieces.Contains(p))) return Problem("missing_draft_piece");
        if (Index.Validate(look.Pieces, Preferences, Locks, remote) is { } bad) return Problem(bad);
        var effective = ReferenceEquals(look,Preview) && !remote ? PreviewSettings! : look;
        if (CheckSetup(effective) is { } problem) return Problem(problem);
        if (Room.Try(effective, Index, Locks) is { } why) return Problem(why);
        Preview = look;
        _edited = ReferenceEquals(effective,look) ? null : effective;
        RemotePreview = remote;
        Problem(null);
        Changed();
        return null;
    }

    internal string? ChangeOption(PartKey key, string group, string[]? values)
    {
        if (!CanKeep || PreviewSettings is not { } current || !current.Pieces.Any(p => p.Key.Mod == key.Mod))
            return Problem("unavailable");
        return UpdatePreview(current.WithOption(key.Mod, group, values));
    }

    internal string? ChangeBaseItem(PartKey key, ulong? id)
    {
        if (!CanKeep || PreviewSettings is not { } current || !current.Pieces.Any(p => p.Key == key) ||
            id.HasValue && (id == 0 || !Room.BaseItems(key).Items.Any(i => i.Id == id))) return Problem("unavailable");
        int slot = current.Pieces.First(p => p.Key == key).Slot;
        var choices = new Dictionary<int,ulong>(current.BaseItems);
        if (id.HasValue) choices[slot] = id.Value;
        else choices.Remove(slot);
        return UpdatePreview(current with { BaseItems = choices });
    }

    private string? UpdatePreview(Ensemble next)
    {
        if (CheckSetup(next) is { } problem) return Problem(problem);
        if (Room.Try(next,Index,Locks) is { } why) return Problem(why);
        _edited = next;
        RemotePreview = false;
        Problem(null);
        Changed();
        return null;
    }

    internal string? Revert(bool remote = false)
    {
        if (remote && (Preview == null || !RemotePreview)) return Problem("no_assistant_preview");
        if (Preview == null && !Room.Trying) return Problem("no_preview");
        Room.Restore();
        Preview = null;
        RemotePreview = false;
        Problem(null);
        Changed();
        return null;
    }

    internal bool CanKeep => Preview != null && Room.Ready && Room.Trying && !Room.Busy && !Room.Failed &&
        Room.Problem.Length == 0 && Index.Validate(Preview.Pieces, Preferences, Locks, false) == null;

    internal void Keep()
    {
        if (!CanKeep) { Problem("unavailable"); return; }
        if (!Room.Keep()) { Problem("unavailable"); return; }
        Preview = null;
        RemotePreview = false;
        Problem(null);
        Changed();
    }

    internal bool SaveLook(Ensemble look, SavedOutfit? replace = null)
    {
        if (Index.Validate(look.Pieces, Preferences, 0, false) is { } why) { Problem(why); return false; }
        if (replace == null && Preferences.Saved.Count >= 250) { Problem("saved_full"); return false; }
        if (replace != null && !Preferences.Saved.Contains(replace)) { Problem("unavailable"); return false; }
        var copy = PreviewSettings is { } active && ReferenceEquals(look.Pieces, Preview!.Pieces)
            ? (active with { Title = look.Title, Reason = look.Reason, Collection=look.Collection, Angle=look.Angle }).Save() : look.Save();
        copy.Name = Words.Plain(copy.Name, 60);
        if (copy.Name.Length == 0) { Problem("name_required"); return false; }
        copy.Collection = Words.Plain(copy.Collection,48);
        copy.Describe(Index);
        if(replace!=null)
        {
            copy.Id=replace.Id;
            if(Photos!=null && (Ensemble.Restore(replace) is not { } old || !old.SameSetup(Ensemble.Restore(copy)!)) &&
                !Photos.Remove(replace.Id)){Problem("photo_storage");return false;}
        }
        if (replace == null) Preferences.Saved.Insert(0, copy);
        else Preferences.Saved[Preferences.Saved.IndexOf(replace)] = copy;
        Problem(null);
        Notice = Loc.Language == "de" ? $"Gespeichert · {copy.Name}" : $"Saved · {copy.Name}";
        Changed(true);
        return true;
    }
}
