namespace FormaCloset.Styling;

[Serializable]
public sealed record StyleVote(int Vote, int Kept);

internal static class StyleMemory
{
    internal static int Affinity(Garment garment, StylePreferences p)
    {
        if (!p.LearnStyle || p.Preferences.GetValueOrDefault(garment.StorageKey) is not { } entry) return 0;
        var vote = Math.Sign(entry.Vote);
        return vote < 0 ? -16 : 9 * vote + Math.Clamp(entry.Kept,0,6);
    }

    private static IEnumerable<string> Features(Garment g)
    {
        if (g.Author.Length > 0) yield return "maker." + g.Author;
        if (g.Kind.Length > 0) yield return "kind." + g.Kind;
        foreach (var tag in g.Suggestions) yield return "style." + tag;
    }

    // Only learn from eligible clothing. A shared tag can nudge a result, but
    // an explicit request and direct feedback always count more.
    internal static Dictionary<string, int> Similar(IEnumerable<Garment> pool, StylePreferences p)
    {
        var result = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        if (!p.LearnStyle || p.Preferences.Count==0) return result;
        foreach (var garment in pool)
        {
            var weight = Affinity(garment,p);
            if (weight==0) continue;
            foreach (var tag in Features(garment))
                result[tag] = result.GetValueOrDefault(tag) + Math.Sign(weight);
        }
        return result;
    }

    internal static int Score(Garment garment, StylePreferences p, Dictionary<string,int> weights)
        => Affinity(garment,p) + (p.LearnStyle && weights.Count>0
            ? Math.Clamp(Features(garment).Sum(k=>weights.GetValueOrDefault(k)),-4,4) : 0);
}

internal sealed partial class OutfitDesk
{
    internal void Remember(Ensemble outfit, int vote, bool confirmedWear = false)
    {
        if (!Preferences.LearnStyle || vote is < -1 or > 1) return;
        foreach (var pick in outfit.Pieces)
        {
            var key = pick.Key.ToString();
            var was = Preferences.Preferences.GetValueOrDefault(key) ?? new StyleVote(0,0);
            var next = confirmedWear ? was with { Kept = Math.Clamp(was.Kept,0,9999)+1 } : was with { Vote=vote };
            if (next.Vote==0 && next.Kept==0) Preferences.Preferences.Remove(key);
            else Preferences.Preferences[key]=next;
        }
        Changed(true);
    }
}
