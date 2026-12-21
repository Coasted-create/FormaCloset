using FormaCloset.Core;

namespace FormaCloset.Styling;

/// <summary>Local starting points. Uses real set membership and metadata. No visual or fit inference from names.</summary>
internal static class OutfitMixer
{
    private static readonly string[] CoreShelves = [Pieces.Top, Pieces.Bottoms, Pieces.Shoes];
    private static readonly string[] Details = [Pieces.Necklace, Pieces.Earrings, Pieces.Gloves, Pieces.Bracelets, Pieces.Head, Pieces.Rings];
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "clothing","gear","female","male","women","accessory","accessories","mod","clothes","fashion","outfit","all"
    };

    internal static Ensemble[] Make(ClothingIndex index, StylePreferences p, int locks, IReadOnlyList<Pick> anchors,
        string brief, int count, int seed, bool colors = false, StylistIntent? intent = null)
    {
        count=Math.Clamp(count,1,OutfitDesk.MaxSuggestions);
        intent ??= new();
        if (!intent.Valid || anchors.Any(a=>a.Slot==intent.Slot))return [];
        if (anchors.Count > 0 && index.Validate(anchors, p, locks) != null) return [];
        var random = new Random(seed);
        var terms = Words.Terms(brief + " " + p.Brief).Where(w => w.Length > 2 && !Generic.Contains(w)).ToArray();
        var banned = Words.Banned(p.Avoid);
        var pool = index.All.Where(g => ClothingIndex.Eligible(g, p, locks, banned)).ToArray();
        bool Match(Garment g,string term) => g.Matches(term,p,colors) || colors && PreviewPalette.Matches(g.Colors,term);
        var memory = StyleMemory.Similar(pool,p);
        var baseScore = pool.ToDictionary(g => g.Key, g =>
            terms.Count(w => Match(g,w)) * 18
            + intent.Score(g,p,colors) + StyleMemory.Score(g,p,memory) + (g.Favorite(p) ? 5 : 0) + (g.Fit == FitHint.Matches ? 2 : 0));
        double Palette(Garment target,IEnumerable<Garment> items)
        {
            if(!colors || !target.Vision.Ready)return 0;
            double best=0;
            foreach(var item in items)
            {
                if(!item.Vision.Ready)continue;
                double sum=0;
                for(int i=0;i<item.Vision.Hue.Length;i++)sum+=item.Vision.Hue[i]*target.Vision.Hue[i];
                best=Math.Max(best,sum);
            }
            return best*6;
        }
        if(intent.Slot>=0)
        {
            var pinned=anchors.Select(p=>index.ByKey[p.Key]).ToArray();
            return pool.Where(g=>g.Fits(intent.Slot) && pinned.All(a=>a.Family!=g.Family))
                .OrderByDescending(g=>baseScore[g.Key]+Palette(g,pinned)+random.NextDouble()*3)
                .DistinctBy(g=>g.Family).Take(count)
                .Select(g=>new Ensemble(Words.Plain(g.Name,60),Slots.Label(intent.Slot)+" · "+
                    string.Join(" · ",new[]{intent.Occasion,intent.Aesthetic,g.Kind}.Where(t=>t!="").Select(StylistIntent.Label)),
                    anchors.Append(new Pick(g.Key,intent.Slot)).OrderBy(t=>t.Slot).ToArray())).ToArray();
        }
        var used = new HashSet<PartKey>();
        var looks = new List<Ensemble>();
        bool de = Loc.Language == "de";
        for (int attempt = 0; attempt < count * 2 && looks.Count < count; ++attempt)
        {
            var chosen = new List<Pick>(anchors);
            var items = chosen.Select(t => index.ByKey[t.Key]).ToList();
            var shelves = items.Select(g => g.Shelf).ToHashSet();
            var words = items.SelectMany(g => g.Tags).Where(t => !Generic.Contains(t)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var coreMissing = CoreShelves.Where(s => !shelves.Contains(s)).ToList();
            if (coreMissing.Contains(Pieces.Bottoms) && items.Any(IsOnePiece)) coreMissing.Remove(Pieces.Bottoms);
            var setFirst = looks.Count == 0;
            foreach (var target in coreMissing.Concat(Details.OrderBy(_ => random.Next())))
            {
                if (chosen.Count >= 10 || shelves.Contains(target) || target == Pieces.Bottoms && items.Any(IsOnePiece)) continue;
                if (Details.Contains(target) && items.Count(g => Details.Contains(g.Shelf)) >= 2) continue;
                Garment? best = null;
                int route = -1;
                double bestScore = double.NegativeInfinity;
                foreach (var g in pool)
                {
                    if (g.Shelf != target || items.Any(o => o.Family == g.Family)) continue;
                    int slot = index.FreeSlot(g, chosen);
                    if (slot < 0 || target == Pieces.Top && shelves.Contains(Pieces.Bottoms) && IsOnePiece(g)) continue;
                    double score = baseScore[g.Key] + Palette(g,items) + random.NextDouble() * (setFirst ? 4 : 9);
                    if (items.Any(o => o.Key.Mod == g.Key.Mod)) score += setFirst ? 30 : 8;
                    else if (g.Author != "" && items.Any(o => o.Author == g.Author)) score += 3;
                    score += Math.Min(3, g.Tags.Count(words.Contains)) * 3;
                    if (used.Contains(g.Family)) score -= 20;
                    if (score <= bestScore) continue;
                    (best, route, bestScore) = (g, slot, score);
                }
                if (best == null) continue;
                chosen.Add(new(best.Key, route));
                items.Add(best);
                shelves.Add(best.Shelf);
                words.UnionWith(best.Tags.Where(t => !Generic.Contains(t)));
            }

            var sorted = chosen.OrderBy(g => g.Slot).ToArray();
            if (chosen.Count <= anchors.Count || looks.Any(other => other.Pieces.SequenceEqual(sorted))) continue;
            var pair = items.GroupBy(g => g.Key.Mod).OrderByDescending(g => g.Count()).First();
            var matching = terms.Where(t => items.Any(g => Match(g,t))).Take(3).ToArray();
            var label = pair.Count() > 1 ? (de ? "Set" : "Matching set") : (de ? "Kombination" : "Mix");
            var title = $"{label} · {Words.Plain(items[0].Name, 45)}";
            var note = de ? "Aus deinen Regalen zusammengestellt." : "Built from your wardrobe shelves.";
            if (pair.Count() > 1) note = de ? $"{pair.Count()} Teile aus demselben Set." : $"{pair.Count()} pieces from one set.";
            if (matching.Length > 0) note += (de ? " Passende Begriffe " : " Matched ") + string.Join(", ", matching) + ".";
            if (anchors.Count > 0) note += de ? $" {anchors.Count} festgelegt." : $" Kept {anchors.Count} draft picks.";
            var mood=string.Join(" · ",new[]{intent.Occasion,intent.Aesthetic}.Where(t=>t!="").Select(StylistIntent.Label));
            if(mood!="")note=mood+" · "+note;
            looks.Add(new(title, note, sorted));
            used.UnionWith(items.Select(g => g.Family));
        }
        return looks.ToArray();
    }

    private static bool IsOnePiece(Garment g) => g.Kind is "dress" or "gown" or "jumpsuit";
}
