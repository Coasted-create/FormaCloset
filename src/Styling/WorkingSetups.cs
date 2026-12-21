using FormaCloset.Core;

namespace FormaCloset.Styling;

[Serializable]
public sealed record WorkingSetup(string Part,string Body,string Stamp,ulong BaseItem,Dictionary<string,string[]> Groups);

internal sealed partial class OutfitDesk
{
    internal WorkingSetup? SetupFor(Garment garment) => Preferences.Working.FirstOrDefault(x =>
        x!=null && x.Part==garment.StorageKey && x.Stamp==garment.Fingerprint && x.Body==Room.Body);

    internal void ForgetSetup(Garment garment)
    {
        Preferences.Working.RemoveAll(x=>x.Part==garment.StorageKey && x.Body==Room.Body);
        Changed(true);
    }

    // Only the user can declare an active setup known-good. A successful Keep can
    // also remember explicit changes. Never learn from a mere suggestion or a try-on.
    internal bool RememberSetup(Ensemble outfit,PartKey? only=null,int verified=0)
    {
        if(only!=null && (!CanKeep || !ReferenceEquals(PreviewSettings,outfit)))return false;
        if(!Preferences.LearnSetups || CheckSetup(outfit)!=null)return false;
        bool saved=false;
        foreach(var pick in outfit.Pieces)
        {
            if(only!=null && only!=pick.Key || only==null && (verified & Slots.Bit(pick.Slot))==0 || !Index.ByKey.TryGetValue(pick.Key,out var garment) ||
                Room.Mismatch(pick.Slot)!=null || (garment.PackageMask & Locks)!=0)continue;
            var groups=new Dictionary<string,string[]>();
            var changes=outfit.Options.GetValueOrDefault(pick.Key.Mod);
            foreach(var group in Room.Options(pick.Key))
            {
                string[]? values=changes?.GetValueOrDefault(group.Group);
                if(values==null && (only!=null || group.Fits))values=group.On.ToArray();
                if(values==null || values.Length>64 || values.Any(v=>v.Length>200 || !group.Choices.Contains(v)) ||
                    (!group.Multi && values.Length!=1) || group.Group.Length>200)continue;
                groups[group.Group]=values.ToArray();
            }
            ulong item=BaseFor(outfit,pick)?.Id??0;
            if(groups.Count>96 || groups.Count==0 && item==0)continue;
            var memory=Preferences.Working;
            memory.RemoveAll(x=>x.Part==garment.StorageKey && x.Body==Room.Body);
            memory.Insert(0,new(garment.StorageKey,Room.Body,garment.Fingerprint,item,groups));
            if(memory.Count>256)memory.RemoveRange(256,memory.Count-256);
            saved=true;
        }
        if(saved)Changed(true);
        return saved;
    }

    internal Ensemble WithDefaults(Ensemble original)=>WithDefaults(original,[]);

    private Ensemble WithDefaults(Ensemble original,IReadOnlyList<Pick> preserve)
    {
        if(!Preferences.LearnSetups || Preferences.Working.Count==0)return original;
        var result=original;
        foreach(var pick in original.Pieces)
        {
            if(preserve.Contains(pick) || !Index.ByKey.TryGetValue(pick.Key,out var item) || (item.PackageMask & Locks)!=0 ||
                SetupFor(item) is not { Groups:not null } memory)continue;
            var candidate=result;
            if(memory.BaseItem!=0 && !candidate.BaseItems.ContainsKey(pick.Slot))
                candidate=candidate with {BaseItems=new Dictionary<int,ulong>(candidate.BaseItems){[pick.Slot]=memory.BaseItem}};
            // Options are package-wide. Extending an existing draft must not
            // silently reconfigure a retained item, including its automatic groups.
            if(!preserve.Any(p=>p.Key.Mod==pick.Key.Mod))
                foreach(var (group,values) in memory.Groups)
                    if(values!=null && candidate.Options.GetValueOrDefault(pick.Key.Mod)?.ContainsKey(group)!=true)
                        candidate=candidate.WithOption(pick.Key.Mod,group,values);
            // Treat the remembered base and its toggles as one unit. If anything
            // changed, use the normal fallback and leave the old choice available for review.
            if(!ReferenceEquals(candidate,result) && CheckSetup(candidate)==null)result=candidate;
        }
        return result;
    }
}
