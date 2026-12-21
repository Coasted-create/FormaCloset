using System.Text.Json;
using FormaCloset.Core;
using FormaCloset.Library;
using FormaCloset.Styling;
using FormaCloset.Wear;
using static LogicTests;

internal static class PriorityTests
{
    internal static void Run(string root)
    {
        int initial=Checks;
        Planning();
        Ownership(root);
        Compact();
        Console.WriteLine($"PASS {Checks-initial} priority assertions including randomized order and ownership checks");
    }

    private static void Planning()
    {
        var g=Fixture.Items();
        var shirt=g[0].Key.Mod;
        var rival=g[4].Key.Mod;
        var other=g[8].Key.Mod;
        var pants=g[1].Key.Mod;
        var look=new Ensemble("Pair","",[Fixture.Pick(g[0]),Fixture.Pick(g[1])]);
        var settings=new PrioritySettings();
        int[] models=new int[10];
        models[1]=234;
        LibMod Mod(string key,int set,bool mixed=false)=>new()
        {
            Directory=key,Name="Mod "+set,Facts=new(){Stamp="stable",DefaultSockets=mixed?new HashSet<Socket>{Socket.Body,Socket.Hair}:new HashSet<Socket>{Socket.Body}},
            Items=new(){Slots=[new(){Slot="Body",Items=[new(7,"Variant",(ulong)set)]}]}
        };
        var index=new ClothingIndex(g,[Mod(rival,234),Mod(other,235),Mod("external",234,true)]);
        var input=new PriorityInput(index,look,settings,0,models);
        var state=new Dictionary<string,PriorityState>{[rival]=new(true,1320),[other]=new(true,int.MaxValue)};
        PriorityState Read(string key)=>state.GetValueOrDefault(key);
        PriorityPlan? Plan(PriorityInput? custom=null)=>PriorityPlanner.Build(custom??input,Read);
        var first=Plan()!;
        Require(first.For(shirt) is {Value:1321,Conflict:false,Rivals:[{SameModel:true}]} && first.For(pants)?.Value==1000,
            "Same model beats weak overlap and ignores unrelated sets in the same slot");
        Require(first.Matches(Plan(input with{Outfit=look with{Pieces=look.Pieces.Reverse().ToArray()}})!),
            "Input order does not change planning");
        state[rival]=new(true,int.MaxValue);
        Require(Plan()!.For(shirt) is {AtLimit:true,Value:1999,Conflict:true} && !first.Matches(Plan()!),
            "No overflow and no automatic escalation past the upper limit");
        state[shirt]=new(true,8724);
        Require(Plan()!.For(shirt)!.Value==8724,"Out-of-range existing values are preserved");
        state.Remove(shirt);
        state[rival]=new(true,1320);
        state["external"]=new(true,1210);
        Require(Plan()!.For(shirt) is {Value:1209,AtLimit:true} bounded && bounded.Rivals.Any(r=>r.Protected && r.SameModel),
            "Mixed gear and hair mod protected without mutating its settings");
        var manual=look.WithPriority(shirt,new("exact",1210));
        Require(Plan(input with {Outfit=manual})!.Blocked,"Exact rules cannot tie a higher protected sibling");
        state["external"]=new(true,int.MinValue);
        Require(Plan()!.Blocked,"INT_MIN protection is fail-closed");
        state.Remove("external");
        settings.Protected.Add(shirt);
        Require(Plan(input with{Outfit=manual})!.For(shirt) is {Value:0,Protected:true,Managed:false},
            "User protection overrides an outfit rule");
        settings.Protected.Clear();
        settings.Defaults[shirt]=new("exact",-412);
        Require(Plan()!.For(shirt) is {Value:-412,Managed:false} &&
            Plan(input with{Outfit=manual})!.For(shirt)!.Value==1210,"Outfit rule overrides custom default");
        settings.Defaults.Clear();
        state[shirt]=new(true,1630);
        Require(Plan(input with{Outfit=look.WithPriority(shirt,new("back"))})!.For(shirt) is {Value:1000,Conflict:true} &&
            Plan(input with{Outfit=look.WithPriority(shirt,new("front"))})!.For(shirt) is {Value:1990,Conflict:false} &&
            Plan(input with{Outfit=look.WithPriority(shirt,new("current"))})!.For(shirt) is {Value:1630,Managed:false},
            "Front, back and current have independent behavior");
        state[shirt]=new(true,42,false,true);
        Require(Plan()==null,"External temporary mod blocks a conflicting preview");
        state.Clear();
        Require(Plan(input with{Locks=Slots.Bit(1)})==null && Plan(input with{Outfit=look.WithPriority("unknown",new())})==null &&
            Plan(input with{Outfit=look.WithPriority(shirt,new("exact",10000))})==null &&
            Plan(input with{Outfit=look.WithPriority(shirt,new("new-rule"))})==null,"Validate locks, mode, keys and numbers");
        int both=Slots.Bit(1)|Slots.Bit(3);
        var shared=g[1] with {Key=new(shirt,Socket.Legs),PackageMask=both};
        var pair=new Ensemble("Same package","",[Fixture.Pick(g[0]),Fixture.Pick(shared)]);
        var one=input with {Index=new([g[0] with{PackageMask=both},shared]),Outfit=pair};
        Require(Plan(one)!.Rows is [{SlotsMask:10}] && Plan(one with{Locks=Slots.Bit(3)})==null,
            "Shared gear takes one priority, including incidental slots for locks");
        var two=input with {Index=new([g[0] with{PackageMask=both},g[1]])};
        Require(Plan(two)!.For(pants)!.Value>Plan(two)!.For(shirt)!.Value,"The intended slot beats incidental files");
        var swap=Plan(two with {Outfit=look.WithPriority(shirt,new("front"))})!;
        Require(swap.For(pants)!.Conflict && swap.For(shirt)!.Value>swap.For(pants)!.Value,"Explicit foreground wins shared slot");
        settings.Protected.Add(pants);
        var incidental=Plan(two with {Outfit=new Ensemble("One","",[Fixture.Pick(g[0])]).WithPriority(shirt,new("exact",1800))});
        Require(incidental?.Blocked==false,"Inactive pinned package does not block a different slot");
        state[pants]=new(true,1380);
        Require(Plan(two with {Outfit=new Ensemble("One","",[Fixture.Pick(g[0])]).WithPriority(shirt,new("exact",1800))})!.Blocked,
            "An overlap outside the picked slot also respects a protected mod");
        state[shirt]=new(false,1700);
        Require(Plan(two with {Outfit=new Ensemble("One","",[Fixture.Pick(g[0])])})!.Blocked,
            "An automatic rule refuses to silently lower a preconfigured disabled mod");
        settings.Protected.Clear();
        settings.Minimum=int.MinValue;
        settings.Maximum=int.MaxValue;
        settings.Defaults[shirt]=new("invalid");
        settings.Repair();
        Require(settings.Band==(1000,1999) && settings.Defaults.Count==0 && !PrioritySettings.ValidBand(9991,9999) &&
            PrioritySettings.ValidBand(9990,9999) && !PrioritySettings.ValidBand(100,108),"Range restrictions and migration");
        Require(WearRules.TryPriority(10,int.MaxValue)==int.MaxValue &&
            WearRules.UnderLayers(1,1,[("cap",int.MinValue,true)]).Priority==int.MinValue,"Legacy extreme priorities do not wrap");
    }

    private static void Ownership(string root)
    {
        var g=Fixture.Items();
        var desk=Fixture.Create(out var room,g);
        var shirt=g[0].Key.Mod;
        var look=Fixture.Choices(g)[0];
        var exact=look.WithPriority(shirt,new("exact",1444));
        Require(!look.SameSetup(exact) && exact.WithPriority(shirt,null).SameSetup(look),"Different outfits and reset");
        var stored=JsonSerializer.Deserialize<SavedOutfit>(JsonSerializer.Serialize(exact.Save()))!;
        Require(Ensemble.Restore(stored)?.SameSetup(exact)==true &&
            exact.WithPieces(look.Pieces.Skip(1)).Priorities.Count==0,"Saved setup roundtrip and prune");
        var file=Path.Combine(root,"priorities.history");
        var history=new SuggestionHistory(file);
        history.Record([exact],desk.Index);
        history.Record([look],desk.Index);
        history.Record([exact],desk.Index);
        var reloaded=new SuggestionHistory(file);
        Require(!reloaded.Failed && reloaded.Entries.Count==2 && Ensemble.Restore(reloaded.Entries[0])!.SameSetup(exact),
            "History keeps independent priority variants, deduplicates repeats");
        desk.Preferences.Saved.Add(stored);
        Require(desk.SetBand(200,800) && !desk.SetBand(-1,500) && desk.SetDefaultPriority(shirt,new("back")) &&
            desk.SetProtection(shirt,true) && !desk.SetDefaultPriority(shirt,new("front")),"Protection and range edits are local");
        Require(desk.EditDraft(look)==null && desk.SetPriority(look,shirt,new("front"))=="invalid_priority" &&
            desk.SetProtection(shirt,false) && desk.SetPriority(look,shirt,new("front"))==null &&
            desk.DraftTarget()?.Priorities[shirt].Mode=="front","Protected draft then editable outfit");
        Require(desk.Try(desk.DraftTarget()!)==null && !desk.SetBand(2,20) && !desk.SetProtection(shirt,true) &&
            !desk.SetDefaultPriority(shirt,new()) && desk.SetPriority(desk.Preview!,shirt,new("exact",1444))==null &&
            room.Previews==2 && room.Keeps==0 && desk.PreviewSettings?.Priorities[shirt].Value==1444,
            "Preview rule redraws, cannot change defaults or Keep automatically");
        desk.Revert();
        desk.SetProtection(shirt,true);
        Require(desk.Preferences.Rename(shirt,"moved") && stored.Priorities.ContainsKey("moved") &&
            desk.Preferences.Priorities.Defaults.ContainsKey("moved") && desk.Preferences.Priorities.Protected.Contains("moved"),
            "Directory changes carry local preferences and saved outfit rules");
        stored.Priorities["moved"]=new("exact",int.MinValue);
        Require(Ensemble.Restore(stored)==null,"Untrusted invalid numeric values rejected");
    }

    private static void Compact()
    {
        var id=Guid.NewGuid();
        var prefs=new PrioritySettings();
        var random=new Random(774);
        var keys=Enumerable.Range(0,84).Select(i=>Fixture.Item(i+1,1,"Garment "+i,Pieces.Top,"top")).ToArray();
        var index=new ClothingIndex(keys);
        var values=new Dictionary<string,PriorityState>();
        var worn=new Dictionary<string,WornRecord>();
        var mod=keys[0].Key.Mod;
        PriorityBatch Review(int locked=0)=>PriorityNormalization.Review(index,prefs,locked,id,"user",worn,k=>values.GetValueOrDefault(k));
        foreach(var item in keys)
        {
            int value=1400+values.Count*2;
            values[item.Key.Mod]=new(true,value);
            worn[item.Key.Mod]=new(){Owner="user",Collection=id,ManagedPriority=value,ManagedStamp=item.Fingerprint};
        }
        var batch=Review();
        Require(batch.Changes.Length==48 && batch.Changes[0].After==1000 && batch.Remaining>0 &&
            batch.SameAs(Review()) && Review(Slots.Bit(1)).Changes.Length==0,"Bounded batch and slot lock");
        void Apply(PriorityBatch change)
        {
            foreach(var c in change.Changes)
            {
                values[c.Mod]=new(true,c.After);
                worn[c.Mod].ManagedPriority=c.After;
            }
        }
        Apply(batch);
        Apply(Review());
        Require(Review().Changes.Length==0 && values.Values.Max(v=>v.Value)==1083,"Repeated reviews converge");
        for(int pass=0;pass<150;pass++)
        {
            prefs.Protected.Clear();
            prefs.Defaults.Clear();
            foreach(var k in values.Keys.ToArray())
            {
                var value=random.Next(900,2400);
                values[k]=new(true,value,random.Next(8)==0,random.Next(12)==0);
                worn[k].ManagedPriority=value+random.Next(2);
                worn[k].ManagedStamp=random.Next(9)==0?"stale":"stable";
                if(random.Next(5)==0)prefs.Protected.Add(k);
                if(random.Next(6)==0)prefs.Defaults[k]=new("current");
            }
            var old=values.OrderBy(pair=>pair.Value.Value).ToArray();
            var review=Review();
            Require(review.Changes.All(c=>c.After>=1000 && c.After<=1999 && c.After<c.Before &&
                !prefs.Protected.Contains(c.Mod) && !prefs.DefaultFor(c.Mod).Fixed &&
                !values[c.Mod].Temporary && !values[c.Mod].Inherited &&
                worn[c.Mod].ManagedPriority==c.Before && worn[c.Mod].ManagedStamp=="stable"),"Owned values only");
            Apply(review);
            Require(old.Zip(old.Skip(1)).All(p=>Math.Sign(p.First.Value.Value-p.Second.Value.Value)==
                Math.Sign(values[p.First.Key].Value-values[p.Second.Key].Value)),"Stable sorting preserves ties and winners");
        }
        values.Clear();prefs.Protected.Clear();prefs.Defaults.Clear();
        values[mod]=new(true,1500);
        worn[mod].ManagedPriority=1500;
        worn[mod].ManagedStamp="stable";
        worn[mod].Collection=Guid.NewGuid();
        Require(Review().Changes.Length==0,"No cross-collection adoption");
        worn[mod].Collection=id;worn[mod].Owner="elsewhere";
        Require(Review().Changes.Length==0,"No cross-character adoption");
    }
}
