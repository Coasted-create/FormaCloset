namespace FormaCloset.Styling;

internal readonly record struct DressContext(uint Job,uint Zone,byte Weather,string? Activity,
    string? JobName,string? Location,string? Sky)
{
    internal bool Ready=>Job!=0 && Zone!=0 && !string.IsNullOrEmpty(Activity);
}

[Serializable]
public sealed record OutfitRule(Guid Outfit,uint Job,uint Zone,byte Weather,string Activity,string Label)
{
    internal int Specificity=>(Job!=0?1:0)+(Zone!=0?1:0)+(Weather!=0?1:0)+(!string.IsNullOrEmpty(Activity)?1:0);
    internal bool Matches(DressContext current)=>current.Ready && Specificity>0 &&
        (Job==0 || Job==current.Job) && (Zone==0 || Zone==current.Zone) &&
        (Weather==0 || Weather==current.Weather) && (string.IsNullOrEmpty(Activity) || Activity==current.Activity);
}

internal sealed partial class OutfitDesk
{
    internal bool AddRule(SavedOutfit target,OutfitRule rule)
    {
        if(Preferences.Rules.Count>=100 || target.Id==Guid.Empty || !Preferences.Saved.Contains(target) ||
            rule.Outfit!=target.Id || rule.Specificity<1 || rule.Label.Length>192 ||
            Preferences.Rules.Any(r=>r.Outfit==target.Id && r.Job==rule.Job && r.Zone==rule.Zone &&
                r.Activity==rule.Activity && r.Weather==rule.Weather))return false;
        Preferences.Rules.Insert(0,rule);
        Changed(true);
        return true;
    }

    internal IEnumerable<(OutfitRule Rule,SavedOutfit Outfit)> Suggestions()
    {
        if(!Preferences.SuggestRules || !Room.Ready || Room.Problem!="" || !Room.Context.Ready)yield break;
        var seen=new HashSet<Guid>();
        foreach(var rule in Preferences.Rules.Where(x=>x!=null && x.Matches(Room.Context)).OrderByDescending(x=>x.Specificity))
        {
            if(!seen.Add(rule.Outfit) || Preferences.Saved.Find(s=>s.Id==rule.Outfit) is not { } target ||
                Ensemble.Restore(target) is not { } look || Index.Validate(look.Pieces,Preferences,Locks,false)!=null)continue;
            yield return (rule,target);
        }
    }

    internal bool TrySuggestion(OutfitRule rule)
    {
        if(HasPreview || Room.Busy || Suggestions().FirstOrDefault(s=>s.Rule==rule).Outfit is not { } saved ||
            Ensemble.Restore(saved) is not { } look)return false;
        return Try(look)==null;
    }
}
