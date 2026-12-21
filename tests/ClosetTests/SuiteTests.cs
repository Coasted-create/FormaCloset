using FormaCloset;
using FormaCloset.Core;
using FormaCloset.Styling;
using FormaCloset.Library;
using static LogicTests;

internal static partial class SuiteTests
{
    internal static void Run(string scratch)
    {
        PhotosAndRecipes(scratch);
        Dynamic();
        Repair();
        Inspection();
        Setups();
        var wardrobe=Fixture.Items();
        var desk=Fixture.Create(out _,wardrobe);
        var looks=desk.Ideas("",9,false,new("evening","elegant",1));
        Require(looks[0].Pieces.Single().Key==wardrobe[8].Key,"Evening intent picks the formal coat");
        var anchored=desk.Ideas("boots",12,true,new("everyday","street"),wardrobe[4]);
        Require(anchored.Length>0 && anchored.All(x=>x.Pieces.Contains(Fixture.Pick(wardrobe[4]))),"Every look has the anchor");
        desk.ToggleLock(1);
        Require(desk.Ideas("",3,false,new(Slot:1)).Length==0 && desk.Ideas("",3,false,new(),wardrobe[4]).Length==0,
            "Requested slots and anchors honor locks");
    }
    private static void PhotosAndRecipes(string scratch)
    {
        var items=Fixture.Items();
        var desk=Fixture.Create(out var room,items);
        var original=Fixture.Choices(items)[0].WithOption(items[0].Key.Mod,"Trim",["Lace"]) with
            {Angle="back",Fit=new(-4,0,-3,2,0),Shape=new(Guid.NewGuid(),1,"local character"),Reason="private detail"};
        room.Groups=[new OptionChip {Group="Trim",Choices=["Lace","Bow"],On=["Bow"]}];
        room.Versions=[new(10398,"Spotted Spencer",131306),new(9283,"Best Man's Jacket",65770)];
        room.Restrictions[9283]=new(1,0);
        room.Dyes=[new(8,"Rose",0xEE6699,false)];
        original.BaseItems[1]=9283;
        original.Dyes[1]=new(8,0);
        var saved=original.Save();
        var folder=Path.Combine(scratch,"photos");
        var book=new Lookbook(folder);
        var jpeg=new byte[]{255,216,255,1,2,255,217};
        Require(!book.Add(saved,[new(Fixture.Choices(items)[1],"back",jpeg)]) && !Directory.Exists(folder),
            "No storage for unrelated photos");
        Require(book.Add(saved,[new(original,"back",jpeg)]) && new Lookbook(folder).Read(saved).Single().Jpeg.SequenceEqual(jpeg),
            "Lookbook image and angle survive reopening");
        Require(!book.Add(saved,[new(original,"../../",jpeg)]) && !book.Add(saved,[new(original,"back",[0])]) &&
            book.Read(saved).Single().Angle=="back","Bad frames cannot replace album");
        File.WriteAllText(Directory.GetFiles(folder).Single(),"{");
        Require(book.Read(saved).Length==0 && book.Remove(saved.Id),"Unreadable image page can be removed");
        var slash=original.WithOption(items[0].Key.Mod,"On/Off",["Bow/Lace"]);
        Require(OutfitRecipe.Share(slash,desk.Index)!=null &&
            OutfitRecipe.Share(original.WithOption(items[0].Key.Mod,"C:/private/secret",["On"]),desk.Index)==null,
            "Slash labels work without exporting absolute paths");
        var code=OutfitRecipe.Share(original,desk.Index)!;
        var payload=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(code[OutfitRecipe.Prefix.Length..]));
        Require(!payload.Contains("private") && !payload.Contains("local character") && !payload.Contains(original.Shape!.Id.ToString()) &&
            !payload.Contains("Jpeg"),"No folder names, character keys or photos in portable recipe");
        Require(OutfitRecipe.Resolve(code,desk,out _) is {Angle:"back"} imported &&
            imported.SameSetup(original with {Shape=null}) && !desk.HasPreview,"Lossless garment settings and manual review");
        desk.ToggleLock(1);
        Require(OutfitRecipe.Resolve(code,desk,out var error)==null && error=="locked_slot","Imports respect locks");
        desk.ToggleLock(1);
        desk.Replace(new(items.Append(Fixture.Item(30,1,items[0].Name,Pieces.Top,items[0].Kind)).ToArray()));
        Require(OutfitRecipe.Resolve(code,desk,out error)==null && error=="ambiguous_recipe","Ambiguous references refused");
        desk.Replace(new(items[1..]));
        Require(OutfitRecipe.Resolve(code,desk,out error)==null && error=="unavailable_item","Missing item refused");
        foreach(var bad in new[]{"","CLOSET2:!!","CLOSET2:"+new string('a',130000),"CLOSET2:e30="})
            Require(OutfitRecipe.Resolve(bad,desk,out _)==null,"Invalid recipe");
    }

    private static void Dynamic()
    {
        var items=Fixture.Items();
        var desk=Fixture.Create(out var room,items);
        var original=Fixture.Choices(items)[0];
        desk.SaveLook(original);
        var saved=desk.Preferences.Saved[0];
        var rule=new OutfitRule(saved.Id,18,42,7,"ride","Rain ride");
        room.Context=new(18,42,7,"ride","JOB","Town","Rain");
        Require(desk.AddRule(saved,rule) && !desk.AddRule(saved,rule) && desk.Suggestions().Single().Rule==rule &&
            room.Previews==0,"Dynamic outfit suggestion is opt-in and does not change clothing");
        Require(!rule.Matches(default) && !rule.Matches(room.Context with {Job=3}) &&
            !rule.Matches(room.Context with {Zone=6}) && !rule.Matches(room.Context with {Weather=10}) &&
            !rule.Matches(room.Context with {Activity="walk"}),"Missing context or alternate activity cannot match");
        desk.SaveLook(original with {Title="Updated"},saved);
        Require(desk.Suggestions().Single().Outfit.Name=="Updated","Assignment follows intentional replacement");
        desk.ToggleLock(1);
        Require(!desk.TrySuggestion(rule),"Dynamic outfit respects lock");
        desk.ToggleLock(1);
        Require(desk.TrySuggestion(rule) && room.Previews==1 && !desk.TrySuggestion(rule),"Explicit try only once");
        desk.Revert();
        desk.Preferences.SuggestRules=false;
        Require(!desk.Suggestions().Any(),"Dynamic feature can be disabled independently");
    }

    private static void Repair()
    {
        var items=Fixture.Items();
        var desk=Fixture.Create(out var room,items);
        var original=Fixture.Choices(items)[0].WithOption(items[0].Key.Mod,"Trim",["Lace"]);
        room.Groups=[new OptionChip {Group="Trim",Choices=["Lace","Bow"],On=["Bow"]}];
        room.Versions=[new(10398,"Spotted Spencer",131306),new(9283,"Best Man's Jacket",65770)];
        original.BaseItems[1]=9283;
        Require(desk.SaveLook(original),"Save stable identity");
        var saved=desk.Preferences.Saved[0];
        Require(!desk.Unused().Contains(items[0]) && desk.Unused().Contains(items[4]),"Unused excludes saved items");
        var newTop=Fixture.Item(19,1,items[0].Name,Pieces.Top,items[0].Kind);
        desk.Replace(new(items[1..].Append(newTop).ToArray()));
        var plan=desk.SuggestRepair(original,saved);
        Require(plan.Matches.Single() is {Restored:true} && plan.Result.BaseItems[1]==9283 &&
            plan.Result.Options[newTop.Key.Mod]["Trim"].Single()=="Lace" && !plan.Result.Options.ContainsKey(items[0].Key.Mod),
            "Renamed folder remaps checked settings exactly");
        Require(desk.ApplyRepair(saved,plan) && desk.Draft.Contains(Fixture.Pick(newTop)) &&
            Ensemble.Restore(saved)!.SameSetup(original),"Confirmed draft repair preserves original");
        desk.LoadDraft([]);
        desk.ToggleLock(1);
        Require(!desk.ApplyRepair(saved,plan) && desk.SuggestRepair(original,saved).Matches.Length==0,"Stale repair and locks");
        desk.ToggleLock(1);
        desk.Preferences.Excluded.Add(newTop.StorageKey);
        Require(desk.SuggestRepair(original,saved).Matches.Length==0,"A maker alone cannot justify a replacement");
        var similar=Fixture.Item(22,1,"Winter Sweater",Pieces.Top,"sweater");
        desk.Replace(new(desk.Index.All.Append(similar).ToArray()));
        var fallback=desk.SuggestRepair(original,saved);
        Require(fallback.Matches.Single().Item==similar && fallback.Result.Options.Count==0 && fallback.Result.BaseItems.Count==0,
            "Similar item excludes blocked pieces and drops old settings");
    }

    private static void Inspection()
    {
        var items=Fixture.Items();
        var desk=Fixture.Create(out var room,items);
        var original=Fixture.Choices(items)[0];
        room.Versions=[new(10398,"Spotted Spencer",131306),new(9283,"Best Man's Jacket",65770)];
        room.Groups=[new OptionChip {Group="Body size",Choices=["A","B"],On=["A"]}];
        room.Body="B";
        room.Missing="base_visible";
        Require(desk.Try(original)==null && desk.Inspect(original).Any(x=>x.Code=="base_visible"),"Missing model identified");
        var fixes=desk.Corrections(original).ToArray();
        Require(fixes.Any(x=>x.Type=="option" && x.Label.Contains("B")) && fixes.Any(x=>x.Type=="base"),"Suggest valid base and size");
        var issue=new FitReport{Problems=[new(FitProblemKind.BodyShowsThrough,BodyRegions.Hips,20,2.4f,[])]};
        room.CheckPoses=(_,_)=>Task.FromResult(PoseFinding.Summarize(1,"Sitting",issue).ToArray());
        Require(desk.StartScan() && desk.Findings.Single() is {Pose:"Sitting",Area:"Hips",Points:20},"Pose and region reported");
        Require(desk.TryCorrection(original,fixes.First(x=>x.Type=="base")) && desk.PreviewSettings!.BaseItems[1]==9283 &&
            desk.ScanStatus=="idle" && !desk.TryCorrection(original,fixes[0]),"Correction invalidates old checks, blocks stale correction");
        var cancelled=false;
        room.CheckPoses=(_,ct)=>{ct.Register(()=>cancelled=true);return Task.FromResult(Array.Empty<PoseFinding>());};
        desk.StartScan();
        desk.Revert();
        Require(cancelled && desk.Findings.Length==0,"Reverting clears scan data");
    }

    private static void Setups()
    {
        var items=Fixture.Items();
        var desk=Fixture.Create(out var room,items);
        var original=Fixture.Choices(items)[0];
        var top=items[0];
        room.Body="Body A";
        room.Groups=[new OptionChip {Group="Size", Choices=["A","B"],On=["A"],Fits=true},
            new OptionChip {Group="Trim",Multi=true,Choices=["Bow","Lace"],On=["Lace"]}];
        room.Versions=[new(10398,"Spotted Spencer",131306),new(9283,"Best Man's Jacket",65770)];
        desk.Try(original);
        Require(desk.Preferences.Working.Count==0 && desk.ChangeBaseItem(top.Key,9283)==null &&
            desk.ChangeOption(top.Key,"Trim",["Bow"])==null && desk.RememberSetup(desk.PreviewSettings!,top.Key),
            "Only explicit confirmation remembers a working setup during preview");
        desk.Revert();
        desk.Present([original],Origin.Assistant);
        var confirmed=desk.Selection!;
        Require(confirmed.BaseItems[1]==9283 && confirmed.Options[top.Key.Mod]["Trim"].Single()=="Bow" &&
            confirmed.Options[top.Key.Mod]["Size"].Single()=="A","Carry body size, working base and toggles to later suggestions");
        var explicitChoice=original.WithOption(top.Key.Mod,"Trim",["Lace"]);
        Require(desk.WithDefaults(explicitChoice).Options[top.Key.Mod]["Trim"].Single()=="Lace","Explicit choices win");
        desk.Present([original],Origin.Saved);
        Require(ReferenceEquals(original,desk.Selection) && original.BaseItems.Count==0,"Saved looks remain exact");
        Require(desk.EditDraft(original)==null && desk.LoadDraft([..original.Pieces,Fixture.Pick(items[7])])==null &&
            desk.DraftLook?.BaseItems.ContainsKey(1)==false && !desk.DraftLook.Options.ContainsKey(top.Key.Mod),
            "Adding an accessory does not reconfigure a saved top");
        room.Body="Body B";
        Require(ReferenceEquals(original,desk.WithDefaults(original)),"Different body skips setup");
        room.Body="Body A";
        room.Versions=room.Versions[..1];
        Require(ReferenceEquals(original,desk.WithDefaults(original)),"Stale base invalidates the remembered combination");
        desk.ForgetSetup(top);
        Require(desk.Preferences.Working.Count==0,"Can forget the remembered choice");
    }
}
