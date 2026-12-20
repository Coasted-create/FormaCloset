using System.Text.RegularExpressions;
using FormaCloset.Core;
using FormaCloset.Library;

namespace FormaCloset.Styling;

internal sealed record ProblemItem(string Title, string Reason);
internal sealed record OutfitRisk(string Code, int Slot, int Other = -1);

internal static partial class WardrobeReview
{
    // These are search suggestions, never equipment decisions. Restrict inference
    // to words from the visible title and user-facing tags, never folder names.
    private static readonly (string Tag, string[] Terms)[] Cues =
    [
        ("evening",["gown","evening","formal","elegant","cocktail","abendkleid","ballgown","tuxedo","velvet"]),
        ("romantic",["lace","ruffled","ribbon","rose","floral","silk","spitze","rüschen"]),
        ("cute",["kawaii","cute","pastel","bow","bows","bunny","heart","süß","schleife"]),
        ("dark",["gothic","goth","noir","dark","vampire","witch"]),
        ("casual",["casual","hoodie","denim","jeans","sneakers","sweater","pullover","tshirt"]),
        ("beach",["beach","bikini","swimwear","swimsuit","badeanzug"]),
        ("sporty",["sport","gym","sneakers","joggers","sportswear","yoga"]),
        ("lingerie",["lingerie","bra","panties","garter","stockings","corset","dessous"]),
        ("winter",["winter","coat","knit","scarf","fleece","mantel"])
    ];

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordsInName();

    internal static string[] Suggest(string title, string kind, string[] tags)
    {
        var words = WordsInName().Matches((title + " " + kind + " " + string.Join(" ",tags)).ToLowerInvariant())
            .Select(m=>m.Value).ToHashSet(StringComparer.Ordinal);
        return Cues.Where(c=>c.Terms.Any(words.Contains) && !tags.Contains(c.Tag,StringComparer.OrdinalIgnoreCase))
            .Select(c=>c.Tag).ToArray();
    }

    private static string Normalize(string title) => string.Join(" ", WordsInName().Matches(title.ToLowerInvariant())
        .Select(m=>m.Value).Where(t=>t is not ("copy" or "kopie" or "duplicate" or "4k" or "2k")));

    internal static Garment[][] Duplicates(Garment[] garments)
        => garments.GroupBy(g=>(Title:Normalize(g.Name), Author:Normalize(g.Author), g.Shelf, g.SlotsMask))
            .Where(group=>group.Key.Title.Length>=3 && group.Select(g=>g.Key.Mod).Distinct().Skip(1).Any())
            .Select(group=>group.ToArray()).ToArray();

    internal static ProblemItem[] Problems(IEnumerable<LibMod> mods, IEnumerable<ClothingSource> rows)
    {
        var result = new Dictionary<string,ProblemItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods)
        {
            var reason = m.Facts?.Broken == true ? "unreadable" : m.Detection?.Problems.Count > 0 ? "detection" : "";
            if (reason != "") result[m.Directory] = new(Words.Plain(m.Name,112),reason);
        }
        foreach (var g in rows.GroupBy(r=>r.Part.Mod))
        {
            if (g.Key.Facts == null || g.Key.Facts.Broken || result.ContainsKey(g.Key.Directory)) continue;
            if (g.Any(r=>r.Part.FitsMe && r.Shelf != Pieces.Hidden && ClothingIndex.IsGear(r.Part.Key.Socket)
                && !r.Part.Versions.Any(v=>v.Id!=0)))
                result[g.Key.Directory] = new(Words.Plain(g.Key.Name,112),"missing_base");
        }
        return result.Values.OrderBy(r=>r.Title).ToArray();
    }
}

internal sealed partial class OutfitDesk
{
    internal OutfitRisk[] Inspect(Ensemble outfit,bool allowForma=true)
    {
        var result = new HashSet<OutfitRisk>();
        int selected = outfit.Pieces.Aggregate(0, (mask,p)=>mask|Slots.Bit(p.Slot));
        var active = ReferenceEquals(PreviewSettings,outfit) || ReferenceEquals(Preview,outfit);
        var used = new HashSet<int>();
        var families = new HashSet<PartKey>();
        var body = Room.Body;
        if (allowForma && Room.Forma is { } bridge && bridge.Status().Shapes)
        {
            if (outfit.Shape is { } shape && bridge.Inspect(shape) is { } warning)
                result.Add(new(warning,-1));
            // A linked editor may see multiple body families on a mixed outfit.
            // Never replace an explicit preference or infer a body from skin alone.
            var familiesOnModel=bridge.Models;
            if (body.Length==0 && familiesOnModel.Length==1) body=familiesOnModel[0];
            else if (body.Length>0 && familiesOnModel.Length>0 && !familiesOnModel.Contains(body,StringComparer.OrdinalIgnoreCase))
                result.Add(new("model_tag",-1));
        }
        else if (allowForma && outfit.Shape!=null) result.Add(new("shapes_disabled",-1));
        var seenMods = new HashSet<string>();
        foreach (var piece in outfit.Pieces)
        {
            var slot = piece.Slot;
            if (!Index.ByKey.TryGetValue(piece.Key,out var item) || !item.Fits(slot))
            { result.Add(new("unavailable_item",slot)); continue; }
            if (!used.Add(slot)) result.Add(new("slot_conflict",slot));
            if (!families.Add(item.Family)) result.Add(new("duplicate_garment",slot));
            if ((item.PackageMask & Locks)!=0) result.Add(new("locked_slot",slot));
            if (item.Fit==FitHint.Different) result.Add(new("body_tag",slot));
            if (active && Room.Mismatch(slot) is { } lost) result.Add(new(lost,slot));
            var rules = RulesFor(outfit,piece);
            foreach (var other in Slots.All(rules.Blocked))
                result.Add(new((Locks & Slots.Bit(other))!=0 ? "locked_slot" :
                    (selected & Slots.Bit(other))!=0 ? "base_conflict" : "covers_slot",slot,other));
            // An overlap in package coverage is a warning. Only actual game
            // equipment restrictions and locks can block the preview.
            foreach (var other in outfit.Pieces)
            {
                if (piece.Key.Mod == other.Key.Mod || !Index.ByKey.TryGetValue(other.Key,out var neighbor)) continue;
                if ((item.PackageMask & Slots.Bit(other.Slot))!=0) result.Add(new("package_overlap",slot,other.Slot));
                if (item.Shelf==Pieces.Top && neighbor.Shelf==Pieces.Bottoms &&
                    item.Kind is "dress" or "gown" or "jumpsuit" or "long coat" or "robe")
                    result.Add(new("hem_overlap",slot,other.Slot));
                if (item.Shelf==Pieces.Shoes && neighbor.Shelf==Pieces.Bottoms &&
                    item.Search.Contains("boot",StringComparison.Ordinal) && neighbor.Kind is "pants" or "trousers" or "jeans")
                    result.Add(new("boot_overlap",slot,other.Slot));
            }
            if (body.Length==0 || !seenMods.Add(piece.Key.Mod)) continue;
            var options = outfit.Options.GetValueOrDefault(piece.Key.Mod);
            foreach (var group in Room.Options(piece.Key))
            {
                var on = options?.GetValueOrDefault(group.Group) ?? group.On;
                var tags = Detect.BodyMods.InAll(on);
                if (tags.Count!=0 && !tags.Contains(body,StringComparer.OrdinalIgnoreCase))
                    result.Add(new("body_option",slot));
            }
        }
        if (CheckSetup(outfit) is { } error && !result.Any(r=>r.Code==error))
            result.Add(new(error,-1));
        return result.OrderBy(r=>r.Slot).ThenBy(r=>r.Code).ToArray();
    }
}
