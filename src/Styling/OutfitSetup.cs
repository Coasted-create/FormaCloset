using FormaCloset.Core;
using FormaCloset.Library;

namespace FormaCloset.Styling;

[Serializable]
public readonly record struct DyePair(byte First, byte Second);
[Serializable]
public sealed record LinkedShape(Guid Id, int Revision, string Name);

internal readonly record struct ItemRules(int Channels, int Blocked);
internal sealed record GameDye(byte Id, string Name, uint Rgb, bool Metallic)
{
    internal string Hex => $"#{Rgb:X6}";
}

internal sealed partial class OutfitDesk
{
    // Work on a new draft, keeping the source and all still usable pieces intact.
    // Never auto-substitute an unrelated garment with a similar name.
    internal int[] RepairSlots(Ensemble look) => look.Pieces
        .Where(p=>!Index.ByKey.TryGetValue(p.Key,out var g) || !g.Fits(p.Slot) || (g.PackageMask & Locks)!=0)
        .Select(p=>p.Slot).ToArray();

    internal string? RepairDraft(Ensemble source, int slot)
    {
        if (HasPreview || !Room.Ready || Room.Busy) return Problem("busy");
        var skipped=RepairSlots(source);
        if (!skipped.Contains(slot) || IsLocked(slot)) return Problem("locked_slot");
        var retained=source.WithPieces(source.Pieces.Where(p=>!skipped.Contains(p.Slot)));
        return EditDraft(retained);
    }

    internal ItemChoice? BaseFor(Ensemble outfit, Pick pick)
    {
        var (items, fallback) = Room.BaseItems(pick.Key);
        return outfit.BaseItems.TryGetValue(pick.Slot, out var id)
            ? items.FirstOrDefault(c => c.Id == id && id != 0) : items.ElementAtOrDefault(fallback);
    }

    internal ItemRules RulesFor(Ensemble outfit, Pick pick) =>
        BaseFor(outfit, pick) is { } item ? Room.Rules(item.Id) : default;

    // Check the whole outfit again after a variant switch. This catches, for
    // example, a robe base which occupies legs or removes the second dye channel.
    internal string? CheckSetup(Ensemble outfit)
    {
        if(!PriorityPlanner.ValidRules(outfit.Priorities,outfit.Pieces))return "invalid_priority";
        if(!outfit.Fit.Valid)return "invalid_fit";
        var used = outfit.Pieces.Aggregate(0, (mask, p) => mask | Slots.Bit(p.Slot));
        if (outfit.BaseItems.Keys.Any(s => (Slots.Bit(s) & used) == 0) ||
            outfit.Dyes.Keys.Any(s => (Slots.Bit(s) & used) == 0) ||
            outfit.Options.Keys.Any(k => !outfit.Pieces.Any(p => p.Key.Mod == k))) return "invalid_slot";
        foreach (var pick in outfit.Pieces)
        {
            var item = BaseFor(outfit, pick);
            if (outfit.BaseItems.ContainsKey(pick.Slot) && item == null) return "invalid_base";
            var rules = item == null ? default : Room.Rules(item.Id);
            if ((rules.Blocked & Locks) != 0) return "locked_slot";
            if ((rules.Blocked & used) != 0) return "base_conflict";
            if (!outfit.Dyes.TryGetValue(pick.Slot, out var dyes)) continue;
            bool Invalid(byte id, int channel) => id != 0 && (channel > rules.Channels || !Room.Dyes.Any(d => d.Id == id));
            if (Invalid(dyes.First,1) || Invalid(dyes.Second,2)) return "invalid_dye";
        }
        foreach (var (mod, changes) in outfit.Options)
        {
            if (changes == null) return "invalid_option";
            var key = outfit.Pieces.First(p => p.Key.Mod == mod).Key;
            var groups = Room.Options(key);
            foreach (var (group, values) in changes)
            {
                var current = groups.FirstOrDefault(g => g.Group == group);
                if (values == null || current == null || !current.Multi && values.Length != 1 ||
                    values.Distinct().Count() != values.Length || !values.All(current.Choices.Contains))
                    return "invalid_option";
            }
        }
        return null;
    }

    internal string? ChooseShape(Ensemble target, LinkedShape? shape)
    {
        if (shape!=null && Room.Forma?.Catalog().Contains(shape)!=true) return Problem("stale_shape");
        if (ReferenceEquals(target,Preview) || ReferenceEquals(target,PreviewSettings))
        {
            if (!CanKeep || PreviewSettings==null) return Problem("busy");
            return UpdatePreview(PreviewSettings with { Shape=shape });
        }
        if (ReferenceEquals(Selection,target))
        {
            Board[Selected]=target with {Shape=shape};
            // The player has changed this board. A previous client cannot take it over.
            ++BoardId;
            if (Source==Origin.Assistant) Source=Origin.Saved;
        }
        else if (target.Pieces.SequenceEqual(Draft)) _draftBase=target with {Shape=shape};
        else return Problem("unavailable");
        Problem(null);
        Changed();
        return null;
    }

    internal string? ApplyPalette(IReadOnlyDictionary<int,DyePair> changes)
    {
        if (!CanKeep || PreviewSettings is not { } current) return Problem("unavailable");
        var next = new Dictionary<int,DyePair>(current.Dyes);
        foreach (var (slot, pair) in changes)
            if (pair == default) next.Remove(slot);
            else next[slot] = pair;
        return UpdatePreview(current with { Dyes = next });
    }

    // Only the assistant's own board can be refined remotely. If it is on
    // screen, the entire validated change is dispatched as one new preview.
    internal string? Refine(int index, Ensemble next)
    {
        if (Source != Origin.Assistant || Board.ElementAtOrDefault(index) is not { } old) return Problem("stale_board");
        if (Draft.Any(p => !next.Pieces.Contains(p))) return Problem("missing_draft_piece");
        if (Index.Validate(next.Pieces, Preferences, Locks) is { } issue) return Problem(issue);
        if (CheckSetup(next) is { } problem) return Problem(problem);
        if (ReferenceEquals(old, Preview))
        {
            if (!RemotePreview) return Problem("manual_preview_active");
            if (!CanKeep) return Problem("busy");
            if (Room.Try(next,Index,Locks) is { } why) return Problem(why);
            Preview = next;
            _edited = null;
        }
        Board[index] = next;
        History.Record([next],Index);
        Problem(null);
        Changed();
        return null;
    }
}
