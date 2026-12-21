using FormaCloset.Core;

namespace FormaCloset.Styling;

[Serializable]
public sealed record GarmentIdentity(string Name,string Maker,string Kind,string Stamp)
{
    internal static GarmentIdentity From(Garment item)=>new(item.Name,item.Author,item.Kind,item.Fingerprint);
    internal bool SameItem(Garment item)=>!string.IsNullOrWhiteSpace(Name) &&
        string.Equals(Name,item.Name,StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Maker,item.Author,StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Kind,item.Kind,StringComparison.OrdinalIgnoreCase);
}

internal sealed record Replacement(int Slot,Garment Item,bool SameItem,bool Restored);
internal sealed record RepairPlan(Ensemble Result,Replacement[] Matches,int Missing);

internal sealed partial class OutfitDesk
{
    // A folder rename can be inferred from stable display metadata. Never write back
    // inferred identities or delete files. Ambiguous results require a fresh setup.
    internal RepairPlan SuggestRepair(Ensemble source,SavedOutfit stored)
    {
        var missing=RepairSlots(source);
        var draft=source.WithPieces(source.Pieces.Where(p=>!missing.Contains(p.Slot)));
        var matches=new List<Replacement>();
        var banned=Words.Banned(Preferences.Avoid);
        foreach(var old in source.Pieces.Where(p=>missing.Contains(p.Slot) && !IsLocked(p.Slot)))
        {
            if(Index.ByKey.TryGetValue(old.Key,out var existing) && (existing.PackageMask & Locks)!=0)continue;
            var identity=stored.Identity?.GetValueOrDefault(old.Slot);
            var words=Tokens(identity?.Name ?? old.Key.Mod);
            var used=draft.Pieces.Select(p=>Index.ByKey[p.Key].Family).ToHashSet();
            var ranked=Index.All.Where(g=>g.Fits(old.Slot) && !used.Contains(g.Family) &&
                ClothingIndex.Eligible(g,Preferences,Locks,banned))
                .Select(g=>(Item:g,Same:identity?.SameItem(g)==true,Score:Score(g)))
                .Where(x=>x.Score>0).OrderByDescending(x=>x.Score).ThenBy(x=>x.Item.Name).Take(12).ToArray();
            foreach(var pick in ranked)
            {
                var next=draft.WithPieces(draft.Pieces.Append(new(pick.Item.Key,old.Slot)));
                var exact=pick.Same && ranked.Count(x=>x.Same && x.Score==pick.Score)==1;
                var restored=false;
                if(exact)
                {
                    var recovered=next;
                    if(source.Priorities.TryGetValue(old.Key.Mod,out var order))
                        recovered=next.WithPriority(pick.Item.Key.Mod,order);
                    if(source.Options.TryGetValue(old.Key.Mod,out var groups))
                        foreach(var (group,values) in groups)
                            recovered=recovered.WithOption(pick.Item.Key.Mod,group,values);
                    if(source.BaseItems.TryGetValue(old.Slot,out var item))recovered.BaseItems[old.Slot]=item;
                    if(source.Dyes.TryGetValue(old.Slot,out var dye))recovered.Dyes[old.Slot]=dye;
                    if(CheckSetup(recovered)==null){next=recovered;restored=true;}
                    else next=draft.WithPieces(next.Pieces);
                }
                if(CheckSetup(next)!=null)continue;
                matches.Add(new(old.Slot,pick.Item,exact,restored));
                draft=next;
                break;
            }

            int Score(Garment item)
            {
                if(identity?.SameItem(item)==true)return identity.Stamp==item.Fingerprint?120:110;
                var score=0;
                if(identity?.Kind is {Length:>0} kind && kind==item.Kind)score+=28;
                foreach(var word in Tokens(item.Name))if(words.Contains(word))score+=10;
                // The creator is a tie-breaker, never sufficient on their own.
                if(score==0)return 0;
                if(identity?.Maker is {Length:>0} maker && maker==item.Author)score+=6;
                return Math.Min(score,90)+(item.Favorite(Preferences)?3:0)+(item.Fit==FitHint.Matches?2:0);
            }
        }
        return new(draft,matches.ToArray(),missing.Length-matches.Count);
    }

    private static HashSet<string> Tokens(string name)=>name.ToLowerInvariant()
        .Split([' ','.','_','-','(',')','[',']','+','♥'],StringSplitOptions.RemoveEmptyEntries)
        .Where(x=>x.Length>=3 && x is not ("mod" or "outfit" or "the" or "set" or "and")).Take(16).ToHashSet();

    internal bool ApplyRepair(SavedOutfit stored,RepairPlan plan)
    {
        if(HasPreview || !Room.Ready || Room.Busy || plan.Matches.Length==0 ||
            Ensemble.Restore(stored) is not { } source)return false;
        var current=SuggestRepair(source,stored);
        if(!current.Result.SameSetup(plan.Result) || CheckSetup(current.Result)!=null)return false;
        return EditDraft(current.Result)==null;
    }

    internal Garment[] Unused()
    {
        var used=Preferences.Saved.SelectMany(s=>s.Pieces.Values).Concat(Preferences.Preferences
            .Where(x=>x.Value.Kept>0).Select(x=>x.Key)).Concat(Worn.Where(x=>x.Key.HasValue)
            .Select(x=>x.Key!.Value.ToString())).ToHashSet();
        // Alternate technical wear routes for a single garment count as one item.
        return Index.All.GroupBy(x=>x.Family).Where(g=>!g.Any(x=>used.Contains(x.StorageKey)))
            .Select(g=>g.First()).ToArray();
    }
}
