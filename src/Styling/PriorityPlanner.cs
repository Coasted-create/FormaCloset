using FormaCloset.Core;
using FormaCloset.Game;
using FormaCloset.Library;

namespace FormaCloset.Styling;

[Serializable]
public sealed record PriorityRule(string Mode="auto", int Value=0)
{
    internal static readonly PriorityRule Automatic=new();
    internal bool Valid=>Mode=="exact" ? Value is >=-9999 and <=9999 :
        Value==0 && Mode is "auto" or "front" or "back" or "current";
    internal bool Fixed=>Mode is "current" or "exact";
}

[Serializable]
public sealed class PrioritySettings
{
    public int Minimum { get; set; }=1000;
    public int Maximum { get; set; }=1999;
    public HashSet<string> Protected { get; set; }=new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string,PriorityRule> Defaults { get; set; }=new(StringComparer.OrdinalIgnoreCase);
    internal static bool ValidBand(int low,int high)=>low is >=0 and <=9990 && high>=low+9 && high<=9999;
    internal (int Low,int High) Band=>ValidBand(Minimum,Maximum)?(Minimum,Maximum):(1000,1999);
    internal void Repair()
    {
        (Minimum,Maximum)=Band;
        Protected=new(Protected??[],StringComparer.OrdinalIgnoreCase);
        var clean=new Dictionary<string,PriorityRule>(StringComparer.OrdinalIgnoreCase);
        foreach(var (key,rule) in Defaults??[])
            if(rule is {Valid:true} && !string.IsNullOrWhiteSpace(key))clean.TryAdd(key,rule);
        Defaults=clean;
    }
    internal bool Rename(string before,string after)
    {
        bool changed=Protected.Remove(before);
        if(changed)Protected.Add(after);
        if(Defaults.Remove(before,out var rule)){Defaults.TryAdd(after,rule);changed=true;}
        return changed;
    }
    internal PriorityRule DefaultFor(string mod)=>Defaults.GetValueOrDefault(mod) is {Valid:true} rule
        ?rule:PriorityRule.Automatic;
    internal PriorityRule RuleFor(Ensemble outfit,string mod)=>Protected.Contains(mod)?new("current"):
        outfit.Priorities.GetValueOrDefault(mod)??DefaultFor(mod);
}

internal static class PriorityEdits
{
    internal static Ensemble WithPriority(this Ensemble outfit,string mod,PriorityRule? rule)
    {
        var orders=new Dictionary<string,PriorityRule>(outfit.Priorities,StringComparer.OrdinalIgnoreCase);
        if(rule==null)orders.Remove(mod);else orders[mod]=rule;
        return outfit with {Priorities=orders};
    }
}

// One record per package. A shared model set is stronger evidence than sharing
// a slot. The observed redrawn model remains authoritative for enabled options.
internal sealed record PriorityMod(string Key,string Name,int Mask,bool Clothing,string Stamp,
    int KnownMask,HashSet<int> Models)
{
    internal bool Covers(int slot,int set)=> (Mask & Slots.Bit(slot))!=0 &&
        (set==0 || (KnownMask & Slots.Bit(slot))==0 || Models.Contains((set<<4)|slot));
    internal bool SharedModel(PriorityMod other,int slot)=>Models.Count>0 && other.Models.Count>0 &&
        Models.Any(model=>(model&15)==slot && other.Models.Contains(model));
    internal bool SameModel(int slot,int set)=>set>0 && Models.Contains((set<<4)|slot);
}

internal sealed class PriorityCatalog
{
    internal readonly Dictionary<string,PriorityMod> Packages=new(StringComparer.OrdinalIgnoreCase);
    internal int EssentialCount {get;}
    internal PriorityCatalog(Dictionary<string,Garment[]> garments,IReadOnlyList<LibMod> mods)
    {
        foreach(var mod in mods)
        {
            string key=mod.Directory;
            if(key.Length==0)continue;
            var rows=garments.GetValueOrDefault(key);
            var mask=rows?.Aggregate(0,(m,g)=>m|g.PackageMask)??0;
            int known=0;
            var models=new HashSet<int>();
            foreach(var group in mod.Items?.Slots??[])
            {
                var place=GearSlots.ByName(group.Slot);
                if(place==null)continue;
                int bits=Slots.For(place.Socket,[place.Id]);
                mask|=bits;
                foreach(var choice in group.Items)
                {
                    if(choice.SetId==0)continue;
                    known|=bits;
                    foreach(int slot in Slots.All(bits))models.Add((choice.SetId<<4)|slot);
                }
            }
            if(mod.Detection!=null)
                foreach(var part in mod.Detection.Parts)mask|=Slots.For(part.Socket);
            if(mod.Facts is { } facts)
            {
                foreach(var socket in facts.Files.Keys.Concat(facts.DefaultSockets).Concat(facts.Codes.Keys))mask|=Slots.For(socket);
                foreach(var group in facts.Groups)
                {
                    foreach(var socket in group.Sockets)mask|=Slots.For(socket);
                    foreach(var option in group.Options)
                        foreach(var socket in option.Sockets)mask|=Slots.For(socket);
                }
                foreach(var slotName in facts.GearSlots)
                    if(GearSlots.ByName(slotName) is { } slot)mask|=Slots.For(slot.Socket,[slot.Id]);
                foreach(var (socket,model) in facts.TargetModels)
                    foreach(int slot in Slots.All(Slots.For(socket)))
                        if((model&65535)!=0)models.Add(((int)(model&65535)<<4)|slot);
            }
            bool clothing=rows is {Length:>0} && ClothingIndex.Package(mod)!=0;
            if(!clothing)EssentialCount++;
            if(mask==0)continue;
            Packages[key]=new(key,Words.Plain(mod.Name,112),mask,clothing,mod.Facts?.Stamp??"",known,models);
        }
        foreach(var (key,rows) in garments)
            if(!Packages.ContainsKey(key) && rows.Length>0)
                Packages[key]=new(key,rows[0].Name,rows.Aggregate(0,(m,g)=>m|g.PackageMask),true,rows[0].Fingerprint,0,[]);
    }
}

internal readonly record struct PriorityState(bool Enabled,int Value,bool Inherited=false,bool Temporary=false);
internal sealed record PriorityInput(ClothingIndex Index,Ensemble Outfit,PrioritySettings Settings,int Locks,int[] Sets)
{
    internal ulong[] ItemIds {get;init;}=new ulong[10];
    internal static PriorityInput From(OutfitDesk desk,Ensemble outfit)
    {
        var sets=new int[10];
        var ids=new ulong[10];
        foreach(var pick in outfit.Pieces)
        {
            if(Slots.Bit(pick.Slot)==0 || desk.BaseFor(outfit,pick) is not { } item)continue;
            sets[pick.Slot]=item.SetId;
            ids[pick.Slot]=item.Id;
        }
        return new(desk.Index,outfit,desk.Preferences.Priorities,desk.Locks,sets){ItemIds=ids};
    }
}

internal sealed record PriorityRival(string Mod,string Name,int Slot,int Value,bool SameModel,bool InLook,
    bool Protected,bool Temporary,bool Inherited);
internal sealed record PriorityRow(PriorityMod Package,int SlotsMask,PriorityState Before,PriorityRule Rule,
    bool Protected,int Value,bool AtLimit,bool Blocked,PriorityRival[] Rivals)
{
    internal bool Managed=>!Protected && !Rule.Fixed && !Blocked;
    internal bool Conflict=>Blocked || Rivals.Any(r=>r.Value>=Value);
    internal string? Tip=>!Conflict?null:Blocked || Protected || Rivals.Any(r=>r.Protected && r.Value>=Value)?"change_base":
        Rule.Fixed || AtLimit?"review_range":"front";
}
internal sealed record PriorityPlan(int Low,int High,PriorityRow[] Rows)
{
    internal bool Blocked=>Rows.Any(r=>r.Blocked);
    internal PriorityRow? For(string mod)=>Rows.FirstOrDefault(r=>r.Package.Key.Equals(mod,StringComparison.OrdinalIgnoreCase));
    internal bool Matches(PriorityPlan next)=>Low==next.Low && High==next.High && Rows.Length==next.Rows.Length &&
        Rows.All(r=>next.For(r.Package.Key) is { } other &&
            r with {Rivals=other.Rivals}==other && r.Rivals.SequenceEqual(other.Rivals));
}

internal static class PriorityPlanner
{
    internal static bool ValidRules(IReadOnlyDictionary<string,PriorityRule> rules,IReadOnlyCollection<Pick> picks)
        =>rules.Count<=picks.Count && rules.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()==rules.Count &&
            rules.All(x=>x.Value is {Valid:true} && picks.Any(p=>p.Key.Mod==x.Key));

    private sealed class Candidate(PriorityMod mod, int slots, PriorityState before, PriorityRule rule, bool pin)
    {
        internal readonly PriorityMod Mod=mod;
        internal readonly int Mask=slots;
        internal readonly PriorityState Before=before;
        internal readonly PriorityRule Rule=rule;
        internal readonly bool Pin=pin;
        internal readonly List<PriorityRival> Outside=[];
        internal readonly List<(Candidate Other,int Slot,bool Exact)> Neighbors=[];
        internal int? Value;
        internal bool Limited,Blocked;
        internal int Order=>Rule.Mode switch {"back"=>0,"front"=>2,_=>1};
    }

    internal static PriorityPlan? Build(PriorityInput input,Func<string,PriorityState> state)
    {
        var outfit=input.Outfit;
        var prefs=input.Settings;
        var (low,high)=prefs.Band;
        if(input.Sets.Length!=10 || outfit.Pieces.Length is <1 or >10 || !ValidRules(outfit.Priorities,outfit.Pieces))return null;
        var packages=input.Index.Priorities.Packages;
        var selected=new Dictionary<string,Candidate>(StringComparer.OrdinalIgnoreCase);
        int occupied=0;
        foreach(var group in outfit.Pieces.GroupBy(p=>p.Key.Mod,StringComparer.OrdinalIgnoreCase))
        {
            if(!packages.TryGetValue(group.Key,out var package) || !package.Clothing ||
                (package.Mask & input.Locks)!=0)return null;
            int mask=0;
            foreach(var p in group)
            {
                int bit=Slots.Bit(p.Slot);
                if((bit&package.Mask)==0 || (occupied&bit)!=0 ||
                    !input.Index.ByKey.TryGetValue(p.Key,out var item) || !item.Fits(p.Slot))return null;
                occupied|=bit;
                mask|=bit;
            }
            var before=state(group.Key);
            if(before.Temporary)return null;
            selected.Add(group.Key,new(package,mask,before,prefs.RuleFor(outfit,group.Key),prefs.Protected.Contains(group.Key)));
        }
        int affected=selected.Values.Aggregate(0,(mask,c)=>mask|c.Mod.Mask);
        foreach(var other in packages.Values)
        {
            if((other.Mask&affected)==0)continue;
            bool chosen=selected.TryGetValue(other.Key,out var participant);
            var existing=chosen?participant!.Before:state(other.Key);
            if(!chosen && !existing.Enabled)continue;
            bool protect=!other.Clothing || prefs.Protected.Contains(other.Key) || (other.Mask&input.Locks)!=0 || existing.Temporary;
            foreach(var c in selected.Values)
            {
                if(c==participant)continue;
                // Priority belongs to the whole package. It can affect a
                // protected mod on a different slot even when that slot is
                // not part of this outfit. Never chase incidental overlaps.
                int mask=other.Mask & (protect?c.Mod.Mask:c.Mask);
                if(mask==0)continue;
                foreach(int slot in Slots.All(mask))
                {
                    int model=input.Sets[slot];
                    bool direct=(c.Mask&Slots.Bit(slot))!=0;
                    bool exact=direct?other.SameModel(slot,model):other.SharedModel(c.Mod,slot);
                    if(direct?!other.Covers(slot,model):!exact && (other.KnownMask&c.Mod.KnownMask&Slots.Bit(slot))!=0)continue;
                    if(chosen)c.Neighbors.Add((participant!,slot,exact));
                    else c.Outside.Add(new(other.Key,other.Name,slot,existing.Value,exact,false,protect,existing.Temporary,existing.Inherited));
                }
            }
        }

        // Place fixed priorities first. Among automatic packages, the one picked
        // for a contested slot should be above incidental files of other sets.
        // An explicit front/back rule breaks a cycle. Ties use stable slot order.
        foreach(var c in selected.Values.Where(c=>c.Rule.Fixed))
            c.Value=c.Rule.Mode=="current"?c.Before.Value:c.Rule.Value;
        var pending=selected.Values.Where(c=>!c.Value.HasValue).ToList();
        while(pending.Count>0)
        {
            var c=pending.OrderBy(p=>p.Order)
                .ThenBy(p=>p.Neighbors.Count(n=>n.Other.Value==null && n.Other.Order==p.Order))
                .ThenBy(p=>p.Mask).ThenBy(p=>p.Mod.Key,StringComparer.OrdinalIgnoreCase).First();
            pending.Remove(c);
            // Foreground reserves room for other items above it. Background is
            // an intentional demotion and does not chase collection priorities.
            long floor=c.Rule.Mode=="front"?high-Math.Min(9,(high-low)/5):low;
            if(c.Rule.Mode!="back")
                foreach(var rival in c.Outside.Where(o=>!o.Protected))floor=Math.Max(floor,(long)rival.Value+1);
            foreach(var (other,_,_) in c.Neighbors)
                if(!other.Pin && other.Value is { } v && (c.Rule.Mode!="back" || other.Order==0))floor=Math.Max(floor,(long)v+1);
            foreach(var other in selected.Values)
                if(other.Value is { } v && other.Order<c.Order && !other.Pin &&
                    other.Neighbors.Any(n=>n.Other==c))floor=Math.Max(floor,(long)v+1);
            long ceiling=Ceiling(c);
            long target=c.Rule.Mode=="back"?floor:Math.Max(floor,c.Before.Value);
            // Automatic rules never escalate past the band, even with an int.MaxValue rival.
            long cap=c.Rule.Mode=="back"?high:Math.Max(high,c.Before.Value);
            if(target>cap || target>ceiling)c.Limited=true;
            target=Math.Min(target,Math.Min(cap,ceiling));
            if(target<c.Before.Value && c.Rule.Mode!="back")
            {
                c.Blocked=true;
                target=c.Before.Value;
            }
            if(target<low)
            {
                if(c.Before.Value<=ceiling)target=c.Before.Value;
                else {c.Blocked=true;target=c.Before.Value;}
            }
            c.Value=(int)target;
        }
        var rows=new List<PriorityRow>();
        foreach(var c in selected.Values)
        {
            if(c.Value!.Value>Ceiling(c))c.Blocked=true;
            var rivals=c.Outside.Concat(c.Neighbors.Select(n=>new PriorityRival(n.Other.Mod.Key,n.Other.Mod.Name,
                n.Slot,n.Other.Value!.Value,n.Exact,true,n.Other.Pin,false,n.Other.Before.Inherited)))
                .OrderByDescending(o=>o.Value).ThenBy(o=>o.Slot).ThenBy(o=>o.Mod,StringComparer.OrdinalIgnoreCase).ToArray();
            rows.Add(new(c.Mod,c.Mask,c.Before,c.Rule,c.Pin,c.Value.Value,c.Limited,c.Blocked,rivals));
        }
        return new(low,high,rows.OrderBy(r=>r.SlotsMask).ToArray());

        static long Ceiling(Candidate c)
        {
            long cap=int.MaxValue;
            void Protect(int value)
            {
                if(c.Before.Enabled && c.Before.Value>value)return;
                // An existing tie can be preserved, never created by an increase.
                cap=Math.Min(cap,c.Before.Value==value?value:(long)value-1);
            }
            foreach(var other in c.Outside.Where(o=>o.Protected))Protect(other.Value);
            foreach(var (other,_,_) in c.Neighbors)if(other.Pin)Protect(other.Before.Value);
            return cap;
        }
    }
}
