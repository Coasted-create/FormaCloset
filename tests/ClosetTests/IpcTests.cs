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
        var temporaryOrders=new Dictionary<string,int>();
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
                    temporaryOrders[(string)a[1]!]=(int)((System.Runtime.CompilerServices.ITuple)a[3]!)[2]!;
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
                    var prior=changes.GetValueOrDefault(mod);
                    changes[mod]=((bool)a[3]!,prior.Item2,prior.Item3??new(),false,false);
                    return 0;
                case "Penumbra.TryInheritMod.V5":
                    if(failure=="restore" && a[1] is "shirt") return 2;
                    changes.Remove((string)a[1]!); return 0;
                case "Penumbra.TrySetModPriority.V5":
                    var key=(string)a[1]!;
                    var number=(int)a[3]!;
                    if((failure=="priority" && key=="boots") ||
                        (failure is "second-order" or "retry-order" && key=="shirt" && number==1000) ||
                        failure=="retry-order" && key=="boots" && number==1500)return 2;
                    var state=changes.GetValueOrDefault(key);
                    changes[key]=(state.Item1,number,state.Item3??new(),false,false);
                    return 0;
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
            source:new(){Stamp="stamp",TargetModels=[(Socket.Body,65770)],DefaultSockets=new HashSet<Socket>{Socket.Body}});
        var boots=Part("boots",Socket.Feet,Pieces.Shoes,"boots");
        var parts=new[]{shirt,boots};
        using var wardrobe=new Wardrobe(ipc,game,settings,()=>{},log,journal,
            key=>parts.FirstOrDefault(p=>p.Key==key),mod=>parts.FirstOrDefault(p=>p.Key.Mod==mod)?.Mod,()=>"")
        {PriorityPinned=mod=>settings.Studio.Priorities.Protected.Contains(mod)};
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
        // Use the real queued Studio path, including version resolution, temporary
        // settings, Keep confirmation, priority-only rollback and both Undo steps.
        int lockMask=0;
        var activeIndex=index;
        wardrobe.CurrentIndex=()=>activeIndex;
        wardrobe.LockedSlots=()=>lockMask;
        var prefs=settings.Studio.Priorities;
        var ids=new ulong[10];ids[1]=9283;ids[4]=1;
        var modelSets=new int[10];modelSets[1]=234;
        var order=new PriorityInput(index,look,prefs,0,modelSets){ItemIds=ids};
        void TryPlan(PriorityInput input)
        {
            Frame();
            wardrobe.PreviewStudio(requests,()=>session.StudioValid(look,index,0),input);
            Frame();
        }
        TryPlan(order with {ItemIds=new ulong[10]});
        Require(!wardrobe.Previewing && temporary.Count==0 && changes.Count==0,"Invalid base selection cannot authorize the planned values");
        var chosen=look.WithPriority("shirt",new("exact",-22));
        TryPlan(order with {Outfit=chosen});
        Require(temporaryOrders["shirt"]==-22 && temporaryOrders["boots"]==1000 && wardrobe.PreviewOrder?.Rows.Length==2,
            "Preview forwards even a negative exact priority. "+wardrobe.Message.Text);
        id=Guid.NewGuid();
        wardrobe.Keep(id,"Manual",requests);
        Frame();
        Require(wardrobe.Step(id)==StepState.Done && changes["shirt"].Item2==-22 && settings.Worn["shirt"].ManagedPriority==null,
            "Manual priority kept without adopting it for normalization. "+wardrobe.Message.Text);
        wardrobe.Undo(id);Frame();
        Require(changes.Count==0 && settings.Worn.Count==0,"Manual priority Undo restores unconfigured mods");
        TryPlan(order);
        changes["shirt"]=(true,1850,new(),false,false);
        id=Guid.NewGuid();wardrobe.Keep(id,"Drift",requests);Frame();
        Require(wardrobe.Step(id)==StepState.Failed && changes.Count==1 && changes["shirt"].Item2==1850,
            "New external priority cancels a stale Keep");
        changes.Clear();
        TryPlan(order);
        lockMask=Slots.Bit(4);
        id=Guid.NewGuid();wardrobe.Keep(id,"Locks",requests);Frame();
        Require(wardrobe.Step(id)==StepState.Failed && changes.Count==0,"Revalidate locks on the framework step");
        lockMask=0;
        TryPlan(order);
        failure="priority";
        id=Guid.NewGuid();wardrobe.Keep(id,"Priority refused",requests);Frame();
        Require(wardrobe.Step(id)==StepState.Failed && changes.Count==0 && settings.Worn.Count==0,"Rollback a refused priority during Keep");
        failure="";
        prefs.Minimum=1500;
        TryPlan(order);
        id=Guid.NewGuid();wardrobe.Keep(id,"Automatic",requests);Frame();Frame();
        Require(wardrobe.Step(id)==StepState.Done && changes.Count==2 && changes.Values.All(value=>value.Item2==1500) &&
            settings.Worn.Values.All(w=>w.ManagedPriority==1500 && w.ManagedStamp=="stamp"),"Track only confirmed automatically assigned values. "+wardrobe.Message.Text);
        prefs.Minimum=1000;
        var batch=wardrobe.ReviewPriorities(index,prefs,0);
        Require(batch is {Changes.Length:2} && journal.NextUndo?.Id==id,"Dry review changes neither collection nor Undo history");
        var count=(equipment.Count,writes.Count,flags.Count);
        prefs.Protected.Add("boots");
        Require(!wardrobe.Normalize(batch!,prefs) && changes.Values.All(v=>v.Item2==1500),"New protection cancels stale normalization");
        prefs.Protected.Clear();
        changes["shirt"]=(true,1501,new(),false,false);
        Require(!wardrobe.Normalize(batch!,prefs) && changes["shirt"].Item2==1501,"New external edit after review is never overwritten");
        changes["shirt"]=(true,1500,new(),false,false);
        var original=collection;
        collection=Guid.NewGuid();
        Require(!wardrobe.Normalize(batch!,prefs),"Do not apply across collections");
        collection=original;
        activeIndex=new(index.All);
        Require(!wardrobe.Normalize(batch!,prefs),"A replaced index requires a new review");
        activeIndex=index;
        failure="second-order";
        Require(!wardrobe.Normalize(batch!,prefs) && changes.Values.All(v=>v.Item2==1500) && journal.NextUndo?.Id==id &&
            settings.Worn.Values.All(w=>w.ManagedPriority==1500),"Failed second write reverses only the first priority");
        failure="retry-order";
        Require(!wardrobe.Normalize(batch!,prefs) && journal.NextUndo is {PriorityOnly:true,Before.Count:1},
            "A refused rollback offers a priority-only retry");
        failure="";
        wardrobe.Undo(journal.NextUndo!.Id);Frame();Frame();
        Require(journal.NextUndo?.Id==id && changes.Values.All(v=>v.Item2==1500),"Retry restoration succeeds");
        Require(wardrobe.Normalize(batch!,prefs) && journal.NextUndo is {PriorityOnly:true} &&
            changes.Values.All(v=>v.Item2==1000) && settings.Worn.Values.All(w=>w.ManagedPriority==1000),
            "Confirmed changes are recorded and verified");
        var priorityId=journal.NextUndo!.Id;
        Frame();
        host.Actor="Someone Else";
        wardrobe.Undo(priorityId);Frame();
        Require(journal.NextUndo?.Id==priorityId && changes["boots"].Item2==1000,"Protect Undo across players");
        host.Actor="Original";
        changes["boots"]=(true,1777,new(),false,false);
        wardrobe.Undo(priorityId);Frame();
        Require(journal.NextUndo?.Id==priorityId && changes["boots"].Item2==1777,"Refuse to erase subsequent external settings on Undo");
        changes["boots"]=(true,1000,new(){{"Toggle",["Gold"]}},false,false);
        prefs.Protected.Add("shirt");
        wardrobe.Undo(priorityId);Frame();
        Require(journal.NextUndo?.Id==priorityId && changes["shirt"].Item2==1000,"New protection blocks priority Undo");
        prefs.Protected.Clear();
        wardrobe.Undo(priorityId);Frame();Frame();
        Require(journal.NextUndo?.Id==id && changes.Values.All(v=>v.Item2==1500) && changes["boots"].Item3["Toggle"].Single()=="Gold" &&
            count==(equipment.Count,writes.Count,flags.Count),"Normalization and its Undo leave items, toggles, enabled flags and Glamourer untouched");
        wardrobe.Undo(id);Frame();Frame();
        Require(changes.Count==0 && journal.NextUndo==null,"Original outfit undo remains intact after priority-only steps");
        wardrobe.CurrentIndex=null;wardrobe.LockedSlots=null;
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
