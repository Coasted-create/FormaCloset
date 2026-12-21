using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FormaCloset;
using FormaCloset.Core;
using FormaCloset.Closet;
using FormaCloset.Game;
using FormaCloset.Styling;
using FormaCloset.Wear;
using Newtonsoft.Json.Linq;
using static LogicTests;

/// <summary>Exercise the shipping session, wardrobe, IPC delegates, queued steps and journal against isolated doubles.</summary>
internal static class IpcTests
{
    internal static void Run(string root)
    {
        int initial=Checks;
        var folder=Directory.CreateDirectory(Path.Combine(root,"ipc")).FullName;
        var host=new LoadTests.Host(folder){Actor="Original"};
        var collection=Guid.NewGuid();
        var temporary=new HashSet<string>();
        var equipment=new List<byte>();
        var itemIds=new List<ulong>();
        var stains=new List<byte[]>();
        var flags=new List<ulong>();
        var writes=new List<string>();
        var changes=new Dictionary<string,(bool,int,Dictionary<string,List<string>>,bool,bool)>();
        bool invalidActor=false,badKey=false,unsupported=false;
        string failure="";
        host.Answer=(channel,a)=>{
            switch(channel)
            {
                case "Glamourer.ApiVersion.V2": return (1,0);
                case "Penumbra.ApiVersion.V5": return (5,0);
                case "Penumbra.GetCollectionForObject.V5": return (true,false,(collection,"Test collection"));
                case "Penumbra.GetAllModSettings":
                    if (failure=="settings" && (bool)a[2]!) return (2,changes);
                    var settings=new Dictionary<string,(bool,int,Dictionary<string,List<string>>,bool,bool)>(changes);
                    if (failure=="competing" && !(bool)a[2]!) settings["shirt"]=(true,20000,new(),false,true);
                    return (0,settings);
                case "Glamourer.GetStateBase64": return (0,"original");
                case "Glamourer.GetState": return (0,new JObject());
                case "Penumbra.SetTemporaryModSettingsPlayer.V5":
                    invalidActor |= a[0] is not 0;
                    badKey |= a[5] is not Ipc.PenumbraKey || a[4] is not "Forma Closet";
                    if(failure=="temp" && a[1] is "boots") return 2;
                    temporary.Add((string)a[1]!);
                    return 0;
                case "Penumbra.RemoveTemporaryModSettings.V5":
                    badKey |= a[^1] is not Ipc.PenumbraKey;
                    temporary.Remove((string)a[1]!); return 0;
                case "Penumbra.RemoveAllTemporaryModSettings.V5":
                    badKey |= a[^1] is not Ipc.PenumbraKey;
                    temporary.Clear(); return 0;
                case "Penumbra.RedrawObject.V5": return null;
                case "Glamourer.SetItem.V3":
                    invalidActor |= a[0] is not 0;
                    equipment.Add((byte)a[1]!);
                    itemIds.Add((ulong)a[2]!);
                    stains.Add(((IEnumerable<byte>)a[3]!).ToArray());
                    return failure=="equip" && equipment.Count%2==0 ? 2 : 0;
                case "Glamourer.ApplyState":
                    invalidActor |= a[1] is not 0 || host.Actor!="Original";
                    flags.Add((ulong)a[3]!); return 0;
                case "Penumbra.TrySetMod.V5":
                    var mod=(string)a[1]!;
                    writes.Add(mod);
                    if((failure=="commit" || failure=="restore") && mod=="boots") return 2;
                    changes[mod]=((bool)a[3]!,0,new(),false,false);
                    return 0;
                case "Penumbra.TryInheritMod.V5":
                    if(failure=="restore" && a[1] is "shirt") return 2;
                    changes.Remove((string)a[1]!); return 0;
                case "Penumbra.TrySetModPriority.V5":
                case "Penumbra.TrySetModSettings.V5": return 0;
                default: unsupported=true; throw new InvalidDataException(channel);
            }
        };
        var settings=new Configuration();
        T Service<T>() where T:class => (T)host.Get(typeof(T));
        using var ipc=new Ipc(Service<IDalamudPluginInterface>());
        using var game=new GameState(Service<IObjectTable>(),Service<IClientState>(),Service<ICondition>());
        var log=Service<IPluginLog>();
        var journal=new Journal(ipc,settings.Worn,()=>{},game.PlayerKey,()=>{},log,folder);
        var shirt=Part("shirt",Socket.Body,Pieces.Top,"sweater",
            items:[new(10398,"Spotted Spencer",131306),new(9283,"Best Man's Jacket",65770)],
            source:new(){TargetModels=[(Socket.Body,65770)],DefaultSockets=new HashSet<Socket>{Socket.Body}});
        var boots=Part("boots",Socket.Feet,Pieces.Shoes,"boots");
        var parts=new[]{shirt,boots};
        using var wardrobe=new Wardrobe(ipc,game,settings,()=>{},log,journal,
            key=>parts.FirstOrDefault(p=>p.Key==key),mod=>parts.FirstOrDefault(p=>p.Key.Mod==mod)?.Mod,()=>"");
        using var session=new ClosetSession(new FakeLibrary([shirt,boots]),wardrobe,new(),()=>{});
        game.Frame(12,0);
        session.Update();
        var index=ClothingIndex.Build(session.StudioClothing(),"",3);
        var look=new Ensemble("Pair","",[new(shirt.Key,1),new(boots.Key,4)]) { Dyes = new() { [1] = new(7,13) } };
        List<TryRequest> requests=[];
        Require(game.PlayerKey()=="Original@0" && ipc.PenumbraAvailable && ipc.GlamourerAvailable,"Test actor and IPC available");
        Require(session.StudioTry(look,index,0,null,copy=>requests=copy.ToList()),"Generate production clothing requests");
        // Advance the simulated redraw gate while leaving the production step queue intact.
        void Frame()
        {
            typeof(Wardrobe).GetField("_redrawAt",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(wardrobe,null);
            game.Frame(12,0);
            wardrobe.Update();
        }
        void Preview()
        {
            Frame();
            wardrobe.PreviewStudio(requests,()=>session.StudioValid(look,index,0));
            Frame();
        }
        Preview();
        Require(wardrobe.Previewing && temporary.SetEquals(["shirt","boots"]) && writes.Count==0,
            "Preview uses two temporary settings only. "+wardrobe.Message.Text);
        Require(equipment.SequenceEqual(shirt.SlotIds.Concat(boots.SlotIds)),"Exact game slots only");
        Require(stains[0].SequenceEqual(new byte[]{7,13}) && stains[1].SequenceEqual(new byte[]{0,0}),
            "Exact two-channel preview stains only on requested piece");
        Require(itemIds[0]==9283,"Glamourer receives targeted jacket instead of Spencer");
        wardrobe.PutBack();
        Frame();
        Require(!wardrobe.Previewing && temporary.Count==0 && flags.Count==1,"Revert restores gear and removes the preview");
        foreach(var scenario in new[]{"competing","temp","equip","settings"})
        {
            failure=scenario;
            equipment.Clear();
            Preview();
            Require(!wardrobe.Previewing && temporary.Count==0 && writes.Count==0 && wardrobe.Message.IsError,
                "Failed preview leaves no temporary settings "+scenario);
        }
        failure="";
        Preview();
        var id=Guid.NewGuid();
        collection=Guid.NewGuid();
        wardrobe.Keep(id,"Changed",requests);
        Frame();
        Require(wardrobe.Step(id)==StepState.Failed && writes.Count==0 && temporary.Count==0,"Collection change refuses Keep");
        Preview();
        var before=flags.Count;
        host.Actor="Someone Else";
        wardrobe.PutBack();
        Frame();
        Require(flags.Count==before && temporary.Count==0,"Never restore equipment on another player");
        host.Actor="Original";
        Preview();
        id=Guid.NewGuid();
        wardrobe.Keep(id,"Pair",requests);
        Frame();
        Require(wardrobe.Step(id)==StepState.Done && changes.Count==2 && temporary.Count==0 && settings.Worn.Count==2,
            "Explicit Keep writes the expected mods. "+wardrobe.Message.Text);
        Require(journal.NextUndo?.EquipmentOnly==true,"Equipment-only journal record");
        host.Actor="Someone Else";
        wardrobe.Undo(id);
        Frame();
        Require(changes.Count==2 && journal.NextUndo!=null,"Undo refuses another player");
        host.Actor="Original";
        var saved=collection;
        collection=Guid.NewGuid();
        wardrobe.Undo(id);
        Frame();
        Require(changes.Count==2 && journal.NextUndo!=null,"Undo refuses another collection");
        collection=saved;
        wardrobe.Undo(id);
        Frame();
        Require(changes.Count==0 && settings.Worn.Count==0 && journal.NextUndo==null,"Undo restores the collection");
        failure="commit";
        Preview();
        id=Guid.NewGuid();
        wardrobe.Keep(id,"Failure",requests);
        Frame();
        Require(wardrobe.Step(id)==StepState.Failed && temporary.Count==0 && changes.Count==0 && settings.Worn.Count==0,
            "A refused Keep rolls back the full outfit");
        failure="restore";
        Preview();
        id=Guid.NewGuid();
        wardrobe.Keep(id,"Partial failure",requests);
        Frame();
        Require(wardrobe.Message.IsError && changes.Count==1 && journal.NextUndo?.Id==id,"Failed restoration stays visible");
        failure="";
        wardrobe.Undo(id);
        Frame();
        Require(changes.Count==0 && journal.NextUndo==null,"Restoration can be retried");
#if WITH_FORMA
        using (var peer=new Forma.Tests.PairedEditor(Path.Combine(root,"paired-wardrobe")))
        {
            var bridge=new FormaCloset.Connection.FormaBridge(peer.Dispatch);
            wardrobe.Forma=bridge;
            var shape=bridge.Catalog().Single();
            var draft=peer.Draft;
            var complete=look with { Shape=shape,Fit=new(0,0,-12,4,0) };
            Frame();
            Require(bridge.Status().Fit && bridge.Begin(null,complete.Fit)==null &&
                peer.Overlay!=null && peer.Worn==null && peer.Draft==draft,"Temporary fit uses current editor");
            bridge.End();
            peer.Frame();
            Require(peer.Overlay==null && peer.Draft==draft && peer.ProfileIntact,"Fit-only release restores original");
            Require(bridge.Begin(shape,new(0,0,-26,0,0))=="invalid_fit" && !bridge.Linked,"Fit bounds at sender");
            Require(bridge.Begin(shape,complete.Fit)==null && peer.Overlay==shape.Name,"Paired shape and fit start");
            Require(session.StudioTry(complete,index,0,look,copy=>requests=copy.ToList()) &&
                requests.All(r=>r.Shape==shape),"Studio propagates the shape through all wear requests");
            Preview();
            id=Guid.NewGuid();
            wardrobe.Keep(id,"Complete",requests);
            Frame();
            Require(wardrobe.Step(id)==StepState.Done && changes.Count==2 && peer.Worn==shape.Name &&
                peer.Overlay==null && journal.NextUndo?.ShapeAfter==shape && peer.Draft==draft && peer.ProfileIntact,
                "Keep clothing and shape with the same journal entry");
            peer.Enabled=false;
            wardrobe.Undo(id);
            Frame();
            Require(changes.Count==2 && journal.NextUndo?.ShapeAfter==shape && peer.Worn==shape.Name,
                "Permission revocation protects both sides from partial undo");
            peer.Enabled=true;
            wardrobe.Undo(id);
            Frame();
            Require(changes.Count==0 && journal.NextUndo==null && peer.Worn==null && peer.ProfileIntact,
                "Undo restores both peers");
            Require(bridge.Begin(shape)==null,"Second overlay");
            Preview();
            id=Guid.NewGuid();
            typeof(Wardrobe).GetField("_redrawAt",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
                .SetValue(wardrobe,DateTime.UtcNow);
            wardrobe.Keep(id,"Expired",requests);
            Require(wardrobe.Step(id)==StepState.Pending && changes.Count==0,"Redraw defers Keep");
            peer.Enabled=false;
            peer.Frame();
            Frame();
            Require(wardrobe.Step(id)==StepState.Failed && changes.Count==0 && peer.Worn==null && !bridge.Linked &&
                journal.NextUndo==null && temporary.Count==0, $"Expired preview cannot commit equipment alone. Step={wardrobe.Step(id)}, mods={changes.Count}, worn={peer.Worn}, lease={bridge.Linked}, journal={journal.NextUndo!=null}, temporary={temporary.Count}, status={wardrobe.Message.Text}");
            peer.Enabled=true;
            Require(bridge.Begin(shape)==null,"Third overlay");
            Preview();
            failure="commit";
            id=Guid.NewGuid();
            wardrobe.Keep(id,"Contested",requests);
            Frame();
            bridge.End();
            peer.Frame();
            Require(wardrobe.Step(id)==StepState.Failed && changes.Count==0 && peer.Worn==null && peer.Overlay==null &&
                peer.Draft==draft && peer.ProfileIntact, "Equipment failure keeps shape temporary and restores the draft");
            failure="";
        }
#endif
        Require(!badKey && !invalidActor && !unsupported && flags.All(v=>v==(Ipc.FlagEquipment|Ipc.FlagOnce)),
            "No customization, foreign temporary key, unrelated IPC or other player");
        Console.WriteLine($"PASS {Checks-initial} real wardrobe steps with simulated Penumbra and Glamourer");
    }
}
