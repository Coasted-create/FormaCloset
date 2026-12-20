using FormaCloset;
using FormaCloset.Core;
using FormaCloset.Closet;
using FormaCloset.Library;
using FormaCloset.Styling;
using FormaCloset.Game;
using FormaCloset.Connection;
using System.Text.Json;

internal static class LogicTests
{
    internal static int Checks;
    internal static void Require(bool good, string description)
    {
        if (!good) throw new InvalidOperationException(description);
        ++Checks;
    }

    internal static LibPart Part(string mod, Socket socket, string shelf, string kind, string[]? tags=null,
        Socket[]? additional=null, bool fits=true, bool broken=false, bool valid=true, bool customize=false,GroupInfo[]? groups=null,
        ItemChoice[]? items=null, ModFacts? source=null)
    {
        var ids = socket == Socket.Rings ? new byte[]{12,14} : PartBuilder.SlotIds(socket, null, null);
        var facts = source ?? new ModFacts
        {
            Groups=groups??[], Tags=tags ?? [], Stamp="stamp", Broken=broken, DefaultSockets=new HashSet<Socket>(additional ?? []) { socket },
            GearSlots = socket==Socket.Rings ? new HashSet<string>{"RFinger","LFinger"} : new HashSet<string>()
        };
        return new LibPart
        {
            Key=new(mod,socket), Mod=new LibMod { Directory=mod,Name=kind+" coat",Facts=facts },
            Info=new PartInfo { Mod=mod,Socket=socket,Piece=shelf,Kind=kind },
            Versions=items!=null ? PartBuilder.Versions(items,socket,facts) : valid ? [new(1,"shirt")] : [],
            Items=items??[], SlotIds=ids,FitsMe=fits,
            Customize= customize ? new Dictionary<string,int>{{"Hair",1}} : new Dictionary<string,int>()
        };
    }

    internal static void Run(string root)
    {
        var g=Fixture.Items();
        var desk=Fixture.Create(out var host,g);
        var index=desk.Index;
        Require(index.All.Length==16,"Item count");
        var filter = new SearchFilter("hoodie cozy",Pieces.Top);
        Require(index.Search(filter,desk.Preferences,0,true,0,9).Total==1,"Multi-keyword match");
        Require(index.Search(new(),desk.Preferences,0,true,3,4).Results.SequenceEqual(g[3..7]),"Pagination");
        Require(index.Search(new(Slot:4),desk.Preferences,Slots.Bit(4),true,0,8).Total==0,"Locked slot absent");
        desk.SetLabel(g[0],"Snowday");
        Require(index.Search(new("snowday"),desk.Preferences,0,true,0,9).Total==1,"custom label");
        desk.Favorite(g[1]);
        Require(index.Search(new(Favorites:true),desk.Preferences,0,true,0,9).Results.Single()==g[1],"favorites");
        desk.Preferences.Avoid="snoWday, HEELS";
        Require(index.Search(new(),desk.Preferences,0,true,0,50).Total==14,"Excluded terms");
        desk.Exclude(g[1]);
        Require(index.Search(new(Favorites:true),desk.Preferences,0,true,0,50).Total==0,"Excluded favorites");
        Require(index.Search(new(Excluded:true),desk.Preferences,0,false,0,50).Total==1,"Manual exclusions available");
        desk.Exclude(g[1]);
        desk.Preferences.Avoid="";
        var combo = Fixture.Choices(g);
        var libraryReview=ClothingIndex.Build([
            new(Part("torn",Socket.Body,Pieces.Top,"shirt",broken:true),g[0].Key,Pieces.Top,"Tops"),
            new(Part("gone",Socket.Body,Pieces.Top,"shirt",valid:false),g[0].Key,Pieces.Top,"Tops")],"",1);
        Require(libraryReview.Problems.Select(p=>p.Reason).Order().SequenceEqual(["missing_base","unreadable"]) &&
            libraryReview.All.Length==0,"Detect unreadable and missing-base clothing separately");
        var copied=Fixture.Item(260,1,"Holiday Sweater (Copy)",Pieces.Top,"sweater");
        Require(new ClothingIndex([g[0],copied,g[1]]).Duplicates.Single().Length==2 &&
            WardrobeReview.Suggest("Midnight lace gown","",[]).Contains("evening"),"Classify styles and keep possible duplicates");
        var memory=Fixture.Create(out var memoryHost,g);
        memory.Remember(combo[0],-1);
        Require(StyleMemory.Affinity(g[0],memory.Preferences)<0 && !memory.Preferences.Excluded.Contains(g[0].StorageKey),
            "Learning never excludes or locks");
        memory.Remember(combo[0],1);
        memory.Remember(combo[0],0,true);
        Require(StyleMemory.Affinity(g[0],memory.Preferences)==10 && memoryHost.Previews==0,"Explicit ratings plus successful Keeps");
        memory.Preferences.LearnStyle=false;
        Require(StyleMemory.Affinity(g[0],memory.Preferences)==0 && StyleMemory.Similar(g,memory.Preferences).Count==0,
            "Pause clears signals from ranking");
        memoryHost.Body="YAB";
        memoryHost.Groups=[new(){Group="Body",Choices=["Rue","YAB"],On=["Rue"]}];
        Require(memory.Inspect(combo[0]).Any(r=>r.Code=="body_option"),"Warn on incompatible active options");
        var annotated = combo[0].WithOption(g[0].Key.Mod,"Body",["YAB"]) with
            {Collection="Evening", Dyes=new(){[1]=new(7,15)},BaseItems=new(){[1]=9283}};
        var paired=annotated with {Shape=new(Guid.NewGuid(),1,"Evening")};
        int probes=0;
        memoryHost.Forma=new FormaBridge(line=>
        {
            probes++;
            return line.Contains("inspect",StringComparison.Ordinal)
                ? JsonSerializer.Serialize(new{ok=false,error="stale_shape"})
                : JsonSerializer.Serialize(new{ok=true,editor=true,shapes=true,protocol=1,models=new[]{"Rue","Unrecognized"}});
        });
        Require(!memory.Inspect(paired,false).Any(r=>r.Code is "model_tag" or "stale_shape") && probes==0,
            "No paired fit details without assistant permission");
        var problems=memory.Inspect(paired);
        Require(problems.Any(r=>r.Code=="model_tag") && problems.Any(r=>r.Code=="stale_shape") &&
            memoryHost.Forma.Models.SequenceEqual(["Rue"]) && probes==2 && !memoryHost.Trying,
            "Warn before preview on conflicting body tags and changed preset without enabling it");
        memoryHost.Body="";
        Require(!memory.Inspect(combo[0]).Any(r=>r.Code=="body_option"),"Single model tag can guide fit when body is unknown");
        memoryHost.Forma=null;
        Require(memory.Inspect(paired).Any(r=>r.Code=="shapes_disabled"),"Warn when a linked shape is offline");
        Require(memory.Present([combo[0],annotated,paired],Origin.Saved)==null &&
            annotated.SameSetup(Ensemble.Restore(annotated.Save())!) && !paired.SameSetup(annotated),
            "Compare versions of one outfit including shape changes");
        Require(memory.Try(combo[0])==null && memory.CanKeepTarget(combo[0]) && !memory.CanKeepTarget(annotated),
            "Changing settings requires a fresh try-on before Keep");
        Require(memory.EditDraft(annotated)==null && memory.DraftLook!.Options.Count==1 &&
            memory.DraftLook.Dyes.Count==1 && memory.DraftLook.Collection=="Evening","Edit keeps settings");
        Require(memory.DraftTarget()!.SameSetup(annotated),"A different draft with identical pieces wins over the previous preview");
        memory.Revert();
        var repair=Fixture.Create(out var repairHost,g);
        repair.Replace(new(g.Skip(1).ToArray()));
        Require(repair.RepairSlots(annotated).SequenceEqual([1]) && repair.RepairDraft(annotated,1)==null &&
            repair.Add(g[4],1)==null && repair.DraftLook!.Pieces.Length==annotated.Pieces.Length &&
            repair.DraftLook.BaseItems.Count==0 && repair.DraftLook.Options.Count==0 && repair.DraftLook.Dyes.Count==0 &&
            annotated.Options.Count==1 && annotated.Pieces.Contains(Fixture.Pick(g[0])) && repairHost.Saves+repairHost.Previews==0,
            "Repair a missing garment in a separate draft without carrying its toggles to the replacement");
        memory.Remove(1);
        Require(memory.DraftLook!.Dyes.Count+memory.DraftLook.BaseItems.Count+memory.DraftLook.Options.Count==0,
            "Edits prune settings from removed pieces");
        Require(memory.SaveLook(annotated) && memory.SaveLook(combo[1],memory.Preferences.Saved[0]) &&
            memory.Preferences.Saved.Single().Name==combo[1].Title,"Explicit replacement updates one saved look");
        var editor=Fixture.Create(out var editorHost,g);
        ItemChoice[] versions=[new(10398,"Spotted Spencer",131306),new(900,"Another set",65771),
            new(9283,"Best Man's Jacket",65770),new(9290,"Alias",65770)];
        var targeted=Part("target",Socket.Body,Pieces.Top,"top",items:versions,
            source:new ModFacts{TargetModels=[(Socket.Body,65770)]});
        Require(targeted.Versions.Select(v=>v.Id).SequenceEqual(new ulong[]{9283,900,10398}) &&
            targeted.VersionOf(9290)==0 && targeted.VersionOf(10398)==2,"IMC match, stable indexes and exact variants");
        Require(PartBuilder.Versions(versions,Socket.Legs,targeted.Mod.Facts)[0].Id==10398,"Scope IMC targets to slot");
        editorHost.Versions=versions;
        editorHost.Groups=[new OptionChip { Group="Trim", Multi=true, Choices=["Bow","Metal"] }];
        Require(editor.CheckSetup(combo[0].WithOption(g[0].Key.Mod,"Missing",["Bow"]))=="invalid_option" &&
            editor.CheckSetup(combo[0].WithOption(g[0].Key.Mod,"Trim",["Not a choice"]))=="invalid_option","Reject stale toggle names");
        Require(editor.Present(combo,Origin.Assistant)==null && editor.Try(combo[0],true)==null,"Option preview");
        Require(editor.ChangeBaseItem(g[0].Key,42)=="unavailable" && editor.ChangeBaseItem(g[0].Key,9283)==null,
            "Validate base item choices");
        Require(editor.ChangeOption(g[0].Key,"Trim",["Bow"])==null && !editor.RemotePreview && !editorHost.CanUndo,"Editing takes manual control");
        editor.SaveLook(combo[0] with {Title="With trim"});
        var savedSettings=Newtonsoft.Json.JsonConvert.DeserializeObject<StylePreferences>(
            Newtonsoft.Json.JsonConvert.SerializeObject(editor.Preferences))!;
        Require(Ensemble.Restore(savedSettings.Saved.Single())!.Options[g[0].Key.Mod]["Trim"].Single()=="Bow","Options saved");
        Require(Ensemble.Restore(savedSettings.Saved.Single())!.BaseItems[1]==9283,"Persist stable item ID with options");
        Require(savedSettings.Rename(g[0].Key.Mod,"Moved") && savedSettings.Saved[0].Options.ContainsKey("Moved"),"Options follow mod rename");
        Require(editor.ChangeOption(g[0].Key,"Trim",null)==null && editor.PreviewSettings!.Options.Count==0,"Reset single group");
        Require(editor.Revert()==null && editorHost.Keeps==0 && editor.ChangeOption(g[0].Key,"Trim",[])!=null,"No write after revert");
        var dyeDesk=Fixture.Create(out var dyeRoom,g);
        dyeRoom.Versions=versions;
        dyeRoom.Restrictions[10398]=new(2,0);
        dyeRoom.Restrictions[9283]=new(1,0);
        dyeRoom.Restrictions[900]=new(1,Slots.Bit(3));
        dyeRoom.Dyes=[new(7,"Pearl",0xF9EEE1,false), new(15,"Orchid",0xA49AC7,false),new(30,"Slate",0x504463,false)];
        var dyePlan=DyeDesigner.Match(dyeRoom.Dyes,DyeDesigner.Themes.Single(t=>t.Id=="lilac"))!;
        var palette=dyePlan.For(dyeDesk,combo[0]);
        Require(palette[1]==new DyePair(15,7) && palette[4]==new DyePair(30,15),"Nearest stains per item and channel");
        Require(dyeDesk.Present(combo,Origin.Assistant)==null && dyeDesk.Try(combo[0],true)==null &&
            dyeDesk.ApplyPalette(palette)==null && !dyeDesk.RemotePreview,"A manual dye change takes control");
        Require(dyeDesk.ChangeBaseItem(g[0].Key,9283)=="invalid_dye" && dyeDesk.ChangeBaseItem(g[0].Key,900)=="base_conflict" &&
            dyeDesk.ApplyPalette(new Dictionary<int,DyePair>{{1,new(211,0)}})=="invalid_dye" && dyeRoom.Previews==2,
            "Reject missing dye channel, blocked legs and fabricated stain atomically");
        dyeDesk.SaveLook(combo[0]);
        Require(Ensemble.Restore(dyeDesk.Preferences.Saved[0])!.Dyes[1]==new DyePair(15,7) && dyeDesk.Revert()==null &&
            dyeRoom.Keeps==0,"Dye pair retained only in saved outfit");
        dyeDesk.ToggleLock(6);
        dyeRoom.Restrictions[900]=new(0,Slots.Bit(6));
        Require(dyeDesk.CheckSetup(combo[0] with { BaseItems = new() { [1]=900 } })=="locked_slot","Base cannot hide a locked neck slot");
        var toggles=new GroupInfo[]{new(){Name="Trim",Type="Imc",Default=3,Options=[new(){Name="Bow"},new(){Name="Metal"}]},
            new(){Name="Style",Type="Single",Options=[new(){Name="A"},new(){Name="B"}]}};
        var outfitParts=new List<LibPart>{Part("set",Socket.Body,Pieces.Top,"top",groups:toggles),
            Part("set",Socket.Legs,Pieces.Bottoms,"skirt",groups:toggles), Part("extra",Socket.Head,Pieces.Head,"hat")};
        var tester=new FakeWardrobe();
        using(var room=new ClosetSession(new FakeLibrary(outfitParts),tester,new(),()=>{}))
        {
            room.Update();
            var catalog=ClothingIndex.Build(room.StudioClothing(),"",3);
            var basic=new Ensemble("Set","",outfitParts.Select(p=>new Pick(p.Key,(int)p.Key.Socket-1)).ToArray());
            var modified=basic.WithOption("set","Trim",[]).WithOption("set","Style",["B"]);
            Require(room.StudioOptions(outfitParts[0].Key).First().On.Count==2,"IMC default mask");
            Require(room.StudioTry(modified,catalog,0,null,tester.Preview) && tester.Permanent==0,"Try modified set");
            Require(tester.Requests.Take(2).All(r=>r.Options!["Trim"].Count==0 && r.Options["Style"].Single()=="B") &&
                tester.Requests[2].Options==null,"Options apply only within a mod");
            Require(!room.StudioTry(basic.WithOption("set","Style",["A","B"]),catalog,0,modified,tester.Preview) &&
                !room.StudioTry(basic.WithOption("set","Trim",["unknown"]),catalog,0,modified,tester.Preview),"Reject invalid settings");
            Require(!room.StudioTry(modified,catalog,Slots.Bit(3),modified,tester.Preview),"Recheck locks");
            room.KeepStudio("Modified");
            Require(tester.Permanent==1 && tester.Requests.First().Options!["Style"].Single()=="B","Keep includes chosen options");
        }
        Require(desk.Add(g[0])==null && desk.Add(g[4])=="slot_conflict" && desk.Draft.Single().Key==g[0].Key,"No silent replacement");
        desk.ToggleLock(1);
        Require(!desk.IsLocked(1),"Prevent locks overlapping draft");
        Require(desk.Add(g[4],1,true)==null && desk.Draft.Single().Key==g[4].Key,"Explicit replacement");
        Require(desk.Present([combo[0]],Origin.Assistant)=="missing_draft_piece","Draft anchors respected");
        desk.LoadDraft([]);
        Require(desk.Present([combo[0],combo[0]],Origin.Assistant)=="duplicate_outfit","No duplicate looks");
        Require(desk.Present(combo,Origin.Assistant)==null && host.Previews==0 && host.Keeps==0,"Proposal is passive");
        Require(desk.Present([combo[0],new("Bad","",[new(g[3].Key,1)])],Origin.Assistant)=="invalid_slot" && desk.Board.Length==3,"Atomic proposals");
        Require(desk.History.Entries.Count==3 && desk.Preferences.Saved.Count==0,"Only valid suggestions enter history");
        var pathHistory=Path.Combine(root,"suggestion-history.json");
        var past=new OutfitDesk(new(),host){ History=new(pathHistory) };
        past.Replace(index);
        Require(past.Present(combo,Origin.Local)==null && past.Present(combo,Origin.Assistant)==null,"Local and assistant history");
        past.ClearBoard();
        var archive=new SuggestionHistory(pathHistory);
        Require(archive.Entries.Count==3 && !archive.Failed && archive.Entries[1].Note==combo[1].Reason,"History survives reload without duplicates");
        var restored=Ensemble.Restore(archive.Entries[1])!;
        Require(past.Present([restored],Origin.History)==null && past.History.Entries[0].Name==combo[0].Title &&
            past.Try(restored,true)=="stale_board" && !host.Trying,"Review does not reorder or permit remote try-on");
        past.ToggleLock(4);
        Require(past.Present([combo[0]],Origin.History)=="locked_slot","History obeys locks");
        archive.Remove(archive.Entries[1]);
        Require(new SuggestionHistory(pathHistory).Entries.Count==2,"History removal persists");
        archive.Rename(g[0].Key.Mod,"NewName");
        Require(new SuggestionHistory(pathHistory).Entries[0].Pieces[1]=="2|NewName","History follows mod renames");
        for(int n=0;n<105;n++) archive.Record([combo[0] with {Title="Item "+n}]);
        Require(new SuggestionHistory(pathHistory).Entries is {Count:100} recent && recent[0].Name=="Item 104","Newest 100 retained");
        File.WriteAllText(pathHistory,"broken");
        archive=new SuggestionHistory(pathHistory);
        archive.Record(combo);
        Require(archive.Failed && File.ReadAllText(pathHistory)=="broken","Protect unreadable history");
        desk.ToggleLock(4);
        Require(desk.Try(combo[0],true)=="locked_slot","Lock change stops old proposal");
        desk.ToggleLock(4);
        Require(desk.Try(combo[0])==null && host.Previews==1,"Manual try");
        Require(desk.Try(combo[1],true)=="manual_preview_active" && desk.Revert(true)=="no_assistant_preview","Remote cannot take manual preview");
        desk.Close();
        Require(host.Puts==1 && !host.Trying,"Manual preview restored on close");
        Require(desk.Try(combo[0],true)==null && desk.Try(combo[2],true)==null && host.Previews==3,"Switch proposals");
        desk.Close();
        Require(!desk.HasPreview && host.Puts==2 && !desk.RemotePreview,"Close restores assistant preview");
        desk.Try(combo[0]);
        host.Busy=true;
        desk.Keep();
        Require(host.Keeps==0,"Block keep during pending redraw");
        host.Busy=false;
        desk.Keep();
        Require(host.Keeps==1 && !desk.HasPreview,"User keep only");
        desk.SaveLook(combo[0]);
        var json=Newtonsoft.Json.JsonConvert.SerializeObject(desk.Preferences);
        var prefs=Newtonsoft.Json.JsonConvert.DeserializeObject<StylePreferences>(json)!;
        var loaded=Ensemble.Restore(prefs.Saved.Single())!;
        Require(loaded.Pieces.ToHashSet().SetEquals(combo[0].Pieces),"Saved roundtrip");
        Require(prefs.Rename(g[0].Key.Mod,"NewName") && prefs.Labels.ContainsKey("2|NewName")
            && prefs.Saved.Single().Pieces[1]=="2|NewName","Labels and saved picks follow renamed mods");
        Require(!json.Contains("Session") && !json.Contains("Preview") && !json.Contains("AllowPhotos"),"No permissions persisted");
        var previous=new PreviousLook("Look",[g[1].Key,g[5].Key,new("missing",Socket.Head)]);
        var split=previous.Resolve(index,Slots.Bit(4));
        Require(split.Skipped==2 && split.Look.Pieces.Single().Key==g[1].Key,"Partial looks report skipped and locked");
        var anchor=Fixture.Pick(g[1]);
        for(int i=0;i<50;i++)
        {
            int mask=Slots.Bit(i%3==0 ? 6 : 0);
            var variants=OutfitMixer.Make(index,desk.Preferences,mask,[anchor],"cozy",3,i);
            Require(variants.Length is > 0 and <=3 && variants.All(v=>v.Pieces.Contains(anchor) &&
                    index.Validate(v.Pieces,desk.Preferences,mask)==null),"Local suggestions respect constraints");
        }
        desk.ResetActor();
        Require(desk.Index.All.Length==0 && desk.Locks==0 && desk.Board.Length==0 && desk.Draft.Count==0,"Actor isolation");

        var pieces = new List<LibPart>
        {
            Part("jacket",Socket.Wrists,Pieces.Top,"jacket",["wool"]),
            Part("bracelet",Socket.Wrists,Pieces.Bracelets,"cuff"),
            Part("ringA",Socket.Rings,Pieces.Rings,"ring"),
            Part("ringB",Socket.Rings,Pieces.Rings,"ring"),
            Part("hair",Socket.Hair,Pieces.Hair,"hair"),
            Part("weapon",Socket.MainHand,Pieces.MainHand,"sword"),
            Part("body",Socket.BodyBase,Pieces.Bodies,"body"),
            Part("mixed",Socket.Body,Pieces.Top,"mixed",additional:[Socket.Hair]),
            Part("broken",Socket.Body,Pieces.Top,"mistake",broken:true),
            Part("blocked",Socket.Body,Pieces.Hidden,"blocked"),
            Part("badfit",Socket.Body,Pieces.Top,"badfit",fits:false),
            Part("missing",Socket.Body,Pieces.Top,"missing",valid:false),
            Part("custom",Socket.Body,Pieces.Top,"custom",customize:true),
            Part("outfit",Socket.Body,Pieces.Top,"outfit",additional:[Socket.Legs])
        };
        var filtered=ClothingIndex.Build(pieces.Select(p=>new ClothingSource(p,p.Key,p.Info.Piece,"title")),"",1);
        Require(filtered.All.Length==5,"Reject non-gear, mixed, broken, hidden, mismatched and unavailable items");
        Require(filtered.Validate([new(pieces[0].Key,7),new(pieces[1].Key,7)],new(),0)=="slot_conflict","Jacket on wrists competes with bracelet");
        Require(filtered.Validate([new(pieces[^1].Key,1)],new(),Slots.Bit(3))=="locked_slot","Package must respect extra slots");
        Require(filtered.Validate([new(pieces[2].Key,8),new(pieces[3].Key,9)],new(),0)==null,"Two ring hands");
        var top=Fixture.Item(17,1,"Blouse",Pieces.Top,"blouse",set:"formal");
        var skirt=Fixture.Item(18,3,"Skirt",Pieces.Bottoms,"skirt",set:"formal");
        var pair=Fixture.Create(out _,[top,skirt,g[1]]);
        Require(pair.AddSet(top,-1)==null && pair.Draft.Count==2,"One-click set");
        pair.LoadDraft([Fixture.Pick(g[1])]);
        Require(pair.AddSet(top,-1)=="slot_conflict" && pair.Draft.Count==1,"No partial set replacement");
        Require(GamePaths.SharedGearFile("chara/equipment/e0002/texture/cloth.tex") &&
            GamePaths.SharedGearFile("chara/accessory/a0234/material/v0001/metal.mtrl") &&
            !GamePaths.SharedGearFile("chara/human/c0201/texture/skin.tex") &&
            !GamePaths.SharedGearFile("chara/equipment/e0002/texture/../../human/a.tex") &&
            !GamePaths.SharedGearFile("chara/equipment/e0002/texture/override.pap"), "Only gear-specific helper files");
        var family=new ClothingIndex([g[0],g[1] with { Family=g[0].Key }]);
        Require(family.Validate([Fixture.Pick(g[0]),Fixture.Pick(g[1])],new(),0)=="duplicate_garment","Same garment through two routes");
        var fake=new FakeWardrobe();
        using var session=new ClosetSession(new FakeLibrary(pieces),fake,new(),()=>{});
        session.Update();
        var snapshot=ClothingIndex.Build(session.StudioClothing(),"",3);
        var rings=new Ensemble("Pair","",[new(pieces[2].Key,8),new(pieces[3].Key,9)]);
        Require(session.StudioTry(rings,snapshot,0,null,fake.Preview),"Dispatch ring pair");
        Require(fake.Requests.Count==2 && fake.Requests[0].Hand==Hands.Right && fake.Requests[1].Hand==Hands.Left,"Preserve assigned hands");
        Require(!session.StudioTry(rings,snapshot,0,null,fake.Preview),"Unowned try is protected");
        session.KeepStudio("Pair");
        Require(fake.Permanent==1 && fake.Requests.Count==2 && fake.Requests.All(x=>!x.Nothing),"Keep only selected hands");
        var part=pieces[0].Key;
        Require(GarmentPhoto.Resolve(root,part,new("feed1234","../foreign.photo.jpg"))==null,"No photo traversal");
        Require(GarmentPhoto.Resolve(root,pieces[4].Key,new("feed1234","image.jpg"))==null,"No character photos");
        Directory.CreateDirectory(root);
        var mock=Path.Combine(root,"ModCloset2.json");
        var old="""{"Worn":{"my mod":{}},"TemporaryPriority":5,"BlenderPath":"unwanted","Closet":{"Hidden":["1|x"],"Language":"de","Moves":{"$type":"ignored","2|y":"top"},"Versions":{"$type":"ignored","2|y":1},"FitChoices":{"$type":"ignored","2|y":{"$type":"ignored","Body":["M"]}},"PhotosOff":true,"PhotoRedo":3},"Studio":{"AllowPhotos":true}}""";
        File.WriteAllText(mock,old);
        var fresh=WardrobeSeed.Create(root,_=>throw new InvalidDataException());
        Require(fresh.Studio.StartedWithShelves && fresh.Closet.PhotoRedo==3 && fresh.Closet.PhotosOff &&
            fresh.Closet.Hidden.Contains("1|x") && fresh.Closet.Moves.Count==1 && fresh.Closet.Versions["2|y"]==1 &&
            fresh.Closet.FitChoices["2|y"].Count==1,"Seed only shelving preferences");
        Require(fresh.Worn.Count==0 && fresh.BlenderPath.Length==0 && fresh.TemporaryPriority==10000 &&
            File.ReadAllText(mock)==old, "No cross-plugin ownership or file changes");
        Console.WriteLine($"PASS {Checks} logic checks");
    }
}
