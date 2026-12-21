using FormaCloset.Wear;

namespace FormaCloset.Styling;

internal sealed record PriorityChange(string Mod,string Name,string Stamp,int Before,int After);
internal sealed record PriorityBatch(Guid Collection,string Owner,int Low,int High,int Locks,ClothingIndex Index,
    PriorityChange[] Changes,int Unchanged,int Remaining)
{
    internal bool SameAs(PriorityBatch other)=>Collection==other.Collection && Owner==other.Owner &&
        Low==other.Low && High==other.High && Locks==other.Locks && ReferenceEquals(Index,other.Index) &&
        Changes.SequenceEqual(other.Changes);
}

internal static class PriorityNormalization
{
    // Allow several passes for a large collection. Collapse downward only,
    // preserving the order (and all existing ties) in every affected slot.
    internal const int BatchSize=48;
    internal static PriorityBatch Review(ClothingIndex index,PrioritySettings settings,int locks,
        Guid collection,string owner,IReadOnlyDictionary<string,WornRecord> worn,Func<string,PriorityState> read)
    {
        var (low,high)=settings.Band;
        var entries=index.Priorities.Packages.Values.Select(m=>(Mod:m,State:read(m.Key)))
            .Where(x=>x.State.Enabled).OrderBy(x=>x.State.Value).ThenBy(x=>x.Mod.Key,StringComparer.OrdinalIgnoreCase);
        var occupied=Enumerable.Repeat(long.MinValue,10).ToArray();
        int remaining=0,unchanged=0;
        var changes=new List<PriorityChange>();
        foreach(var group in entries.GroupBy(x=>x.State.Value))
        {
            var tied=0;
            int touched=0;
            foreach(var x in group){tied|=touched&x.Mod.Mask;touched|=x.Mod.Mask;}
            foreach(var (mod,value) in group)
            {
                int next=value.Value;
                if(mod.Clothing && (mod.Mask & (locks|tied))==0 && !value.Inherited && !value.Temporary &&
                    !settings.Protected.Contains(mod.Key) && !settings.DefaultFor(mod.Key).Fixed &&
                    worn.TryGetValue(mod.Key,out var record) && record.Owner==owner && record.Collection==collection &&
                    record.ManagedStamp==mod.Stamp && !string.IsNullOrEmpty(mod.Stamp) && record.ManagedPriority==value.Value)
                {
                    long target=low;
                    foreach(int slot in Slots.All(mod.Mask))target=Math.Max(target,occupied[slot]+1);
                    if(target<value.Value && target<=high)
                    {
                        if(changes.Count==BatchSize)remaining++;
                        else
                        {
                            next=(int)target;
                            changes.Add(new(mod.Key,mod.Name,mod.Stamp,value.Value,next));
                        }
                    }
                    else ++unchanged;
                }
                foreach(int slot in Slots.All(mod.Mask))occupied[slot]=Math.Max(occupied[slot],next);
            }
        }
        return new(collection,owner,low,high,locks,index,changes.ToArray(),unchanged,remaining);
    }
}

internal sealed partial class OutfitDesk
{
    internal string? SetPriority(Ensemble target,string mod,PriorityRule? rule)
    {
        if(rule is {Valid:false} || Preferences.Priorities.Protected.Contains(mod) ||
            !target.Pieces.Any(p=>p.Key.Mod==mod) || !Index.Sets.TryGetValue(mod,out var parts) ||
            parts.Any(p=>(Locks&p.PackageMask)!=0))return Problem("invalid_priority");
        if(Room.Busy)return Problem("busy");
        if(ReferenceEquals(target,Preview) || ReferenceEquals(target,PreviewSettings))
        {
            if(!CanKeep || PreviewSettings==null)return Problem("busy");
            return UpdatePreview(PreviewSettings.WithPriority(mod,rule));
        }
        var next=target.WithPriority(mod,rule);
        if(ReferenceEquals(Selection,target))
        {
            Board[Selected]=next;
            ++BoardId;
            if(Source==Origin.Assistant)Source=Origin.Saved;
        }
        else if((ReferenceEquals(target,_draftBase) || _draftBase==null) && target.Pieces.Length==Draft.Count && target.Pieces.All(Draft.Contains))_draftBase=next;
        else return Problem("unavailable");
        Problem(null);
        Changed();
        return null;
    }

    internal bool SetBand(int low,int high)
    {
        if(HasPreview || Room.Busy || !PrioritySettings.ValidBand(low,high))return false;
        (Preferences.Priorities.Minimum,Preferences.Priorities.Maximum)=(low,high);
        Changed(true);
        return true;
    }

    internal bool SetProtection(string mod,bool pin)
    {
        if(HasPreview || Room.Busy || !Index.Sets.ContainsKey(mod))return false;
        var current=Preferences.Priorities.Protected;
        if(pin?!current.Add(mod):!current.Remove(mod))return false;
        Changed(true);
        return true;
    }

    internal bool SetDefaultPriority(string mod,PriorityRule rule)
    {
        if(HasPreview || Room.Busy || !rule.Valid || Preferences.Priorities.Protected.Contains(mod) ||
            !Index.Sets.ContainsKey(mod))return false;
        if(rule.Mode=="auto")Preferences.Priorities.Defaults.Remove(mod);
        else Preferences.Priorities.Defaults[mod]=rule;
        Changed(true);
        return true;
    }
}
