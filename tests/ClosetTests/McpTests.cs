using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FormaCloset.Closet;
using FormaCloset.Connection;
using FormaCloset.Styling;
using static LogicTests;

internal static class McpTests
{
    internal static void Run(string root)
    {
        int initial=Checks;
        var tools=AssistantTools.Find();
        string shell=tools.Shell ?? throw new InvalidOperationException("PowerShell 7 needed");
        string projects=Path.Combine(root,"assistant");
        string workspace=AssistantWorkspace.Prepare(AssistantApp.Codex,shell,projects);
        string code=AssistantWorkspace.Prepare(AssistantApp.ClaudeCode,shell,projects);
        string desktop=AssistantWorkspace.Prepare(AssistantApp.ClaudeDesktop,shell,projects);
        Require(File.ReadAllText(Path.Combine(workspace,".codex","config.toml")).Contains("[mcp_servers.forma_closet]") &&
            File.ReadAllText(Path.Combine(workspace,"AGENTS.md")).Contains("closet_propose"),"Codex project");
        Require(JsonNode.Parse(File.ReadAllText(Path.Combine(code,".mcp.json")))!["mcpServers"]!["forma_closet"]!["type"]!.ToString()=="stdio" &&
            File.ReadAllText(Path.Combine(code,"CLAUDE.md")).Contains("closet_status"),"Claude project");
        Require(AssistantWorkspace.Prepare(AssistantApp.ClaudeCode,shell,projects)==code,"Project repeat");
        File.AppendAllText(Path.Combine(code,"CLAUDE.md"),"\nPersonal note");
        Require(AssistantWorkspace.Prepare(AssistantApp.ClaudeCode,shell,projects)!=code &&
            File.ReadAllText(Path.Combine(code,"CLAUDE.md")).EndsWith("Personal note"),"Preserve custom workspace");
        string config=Path.Combine(root,"sample-desktop.json");
        var old="""{"preferences":{"locale":"en"},"mcpServers":{"forma":{"command":"unrelated"}}}""";
        File.WriteAllText(config,old);
        var install=ClaudeDesktopSetup.Install(config,desktop,shell);
        Require(install==DesktopInstall.Installed,$"Desktop example install ({install})");
        var built=JsonNode.Parse(File.ReadAllText(config))!;
        Require(built["mcpServers"]!["forma"]!["command"]!.ToString()=="unrelated" &&
            built["preferences"]!["locale"]!.ToString()=="en" && built["mcpServers"]!["forma_closet"]!=null,"Preserve other servers");
        Require(ClaudeDesktopSetup.Install(config,desktop,shell)==DesktopInstall.Current &&
            Directory.GetFiles(root,"sample-desktop.json.*.bak").Any(file=>File.ReadAllText(file)==old),"Desktop backup and repeat");
        var custom="""{"mcpServers":{"forma_closet":{"command":"personal"}}}""";
        File.WriteAllText(config,custom);
        Require(ClaudeDesktopSetup.Install(config,desktop,shell)==DesktopInstall.Conflict && File.ReadAllText(config)==custom,"Preserve conflicting entry");
        var commands=new List<ProcessStartInfo>();
        var launch=AssistantLaunch.Start(AssistantApp.Codex,AssistantAction.Open,tools with { CodexDesktop=true },
            "Check closet_status only.",projects,commands.Add);
        Require(launch.Outcome==AssistantOutcome.Chat && commands.Single().FileName.StartsWith("codex://new?path=") &&
            commands.Single().FileName.Contains("closet_status"),"Unsent Codex link");
        var desk=Fixture.Create(out var host);
        var items=desk.Index.All;
        var sample=items[0];
        sample.Colors=[new("red",0xBB2211,75)];
        string hash=PhotoStore.Hash(sample.Key.ToString());
        string imageName=Path.Combine(hash[..2],hash+"-abc12345.photo.png");
        Directory.CreateDirectory(Path.Combine(root,hash[..2]));
        using(var picture=new Bitmap(4,4))
        {
            picture.SetPixel(0,0,Color.Teal);
            picture.Save(Path.Combine(root,imageName),System.Drawing.Imaging.ImageFormat.Png);
        }
        var photo=GarmentPhoto.Resolve(root,sample.Key,new("abc12345",imageName))!;
        Require(photo.Read()?.Type=="image/png","Exact photo validation");
        host.Photos.Add(sample.Key,photo);
        desk.SaveLook(Fixture.Choices(items)[0]);
        int saves=host.Saves;
        using var link=new StylistLink(desk);
        Require(!link.Listening && !link.AllowPreview && !link.AllowPhotos,"Opt-in defaults");
        var pipe="FormaCloset.Tests."+Guid.NewGuid().ToString("N");
        Require(link.Start(pipe),"Could not create current-user Windows pipe");
        using (var other=new StylistLink(desk)) Require(!other.Start(pipe),"Second instance rejected");
        var direct=link.Handle("""{"tool":"closet_status","tool":"closet_saved","arguments":{}}""").Result;
        Require(direct.Contains("bad_arguments"),"Reject duplicate fields");
        var path=Path.Combine(workspace,"tools","ClosetChat.ps1");
        // Scope this test to an unpredictable pipe. All other bytes come directly from the plugin assembly.
        File.WriteAllText(path,File.ReadAllText(path).Replace("FormaCloset.Stylist.v1",pipe));
        using var child=new Process {StartInfo=new ProcessStartInfo(shell)
        {
            CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=workspace,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=new UTF8Encoding(false),
            ArgumentList={"-NoLogo","-NoProfile","-NonInteractive","-File",Path.Combine(workspace,"tools","ClosetMcp.ps1")}
        }};
        child.Start();
        var stderr=child.StandardError.ReadToEndAsync();
        int rpc=0;
        Action? frame=null;
        JsonNode Send(string method,object parameters)
        {
            var id=++rpc;
            child.StandardInput.WriteLine(JsonSerializer.Serialize(new{jsonrpc="2.0",id,method,@params=parameters}));
            var pending=child.StandardOutput.ReadLineAsync();
            var timer=Stopwatch.StartNew();
            while(!pending.IsCompleted && timer.ElapsedMilliseconds<12000)
            {
                frame?.Invoke();
                link.Update();
                Thread.Sleep(3);
            }
            if (!pending.IsCompleted || pending.Result==null) throw new InvalidOperationException("MCP reply missing "+(stderr.IsCompleted?stderr.Result:""));
            var reply=JsonNode.Parse(pending.Result)!;
            Require(reply["id"]!.GetValue<int>()==id,"One reply per request");
            return reply;
        }
        JsonNode Tool(string name,object arguments,bool error=false)
        {
            var reply=Send("tools/call",new{name,arguments});
            var result=reply["result"] ?? throw new InvalidDataException(reply.ToString());
            Require(result["isError"]!.GetValue<bool>()==error,$"{name} unexpected response "+result["content"]![0]!["text"]!.ToString()[..Math.Min(120,result["content"]![0]!["text"]!.ToString().Length)]);
            if(error || name is "closet_photos" or "closet_view") return result;
            return JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!;
        }
        try
        {
            Require(Send("tools/list",new{})["error"]!=null,"Handshake required");
            var init=Send("initialize",new{protocolVersion="2025-11-25",capabilities=new{},clientInfo=new{name="Test",version="0"}});
            Require(init["result"]!["serverInfo"]!["name"]!.ToString()=="forma_closet","MCP initialize");
            child.StandardInput.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            var list=Send("tools/list",new{})["result"]!["tools"]!.AsArray();
            Require(list.Count==16 && list.All(n=>!n!["name"]!.ToString().Contains("keep")),"No persistent writes");
            Require(Send("tools/call",new{name="closet_keep",arguments=new{}})["error"]!=null,"Unknown tool refused");
            var modern=Send("server/discover",new{_meta=new Dictionary<string,string>{{"io.modelcontextprotocol/protocolVersion","2026-07-28"}}});
            Require(modern["result"]!["resultType"]!.ToString()=="complete","Discovery");
            var state=Tool("closet_status",new{});
            string session=state["session"]!.GetValue<string>();
            long revision=state["revision"]!.GetValue<long>();
            Require(state["eligible"]!.GetValue<int>()==16 && link.Connected && !state["access"]!["preview"]!.GetValue<bool>(),"Default proposal-only status");
            Tool("closet_search",new{session,revision,untrusted="not accepted"},true);
            Tool("closet_search",new{session,revision,limit=41},true);
            Tool("closet_search",new{session,revision=revision+1},true);
            Tool("closet_search",new{session=new string('a',32),revision},true);
            var results=Tool("closet_search",new{session,revision,slot="body",query="sweater"});
            Require(!results.ToString().Contains("private-test") && results["items"]!.AsArray().Count==1 &&
                !results["items"]![0]!["photo"]!.GetValue<bool>(),"Filtered wardrobe metadata");
            Tool("closet_photos",new{session,revision,ids=new[]{sample.Id}},true);
            Tool("closet_search",new{session,revision,color="red"},true);
            Require(!results.ToString().Contains("BB2211") && state["previewColors"]!.AsArray().Count==0,
                "Color information requires photo permission");
            Tool("closet_preview",new{session,revision,board=1,choice=1},true);
            var saved=Tool("closet_saved",new{session,revision});
            Require(saved["total"]!.GetValue<int>()==1,"Saved outfit available");
            var candidates=Tool("closet_ideas",new{session,revision,query="cozy",seed=100});
            Require(candidates["outfits"]!.AsArray().Count>0,"Local ideas");
            var bad=new{session,revision,outfits=new[]{new{title="Invalid",reason="Conflict",items=new[]{new{id=items[0].Id,slot="body"},new{id=items[4].Id,slot="body"}}}}};
            Tool("closet_propose",bad,true);
            Require(desk.Board.Length==0 && host.Previews==0,"Invalid board atomic");
            var many=items.Take(15).Select((item,i)=>new{title=$"Look {i+1}",reason=new string('花',260),
                items=new[]{new{id=item.Id,slot=Slots.Names[Fixture.Pick(item).Slot]}}}).ToArray();
            var large=Tool("closet_propose",new{session,revision,outfits=many});
            revision=desk.Revision;
            int groupId=desk.BoardId;
            Require(desk.Board.Length==15 && desk.History.Entries.Count>=15 && !host.Trying,"15 distinct proposals in one call");
            Tool("closet_propose",new{session,revision,outfits=many.Append(many[0]).ToArray()},true);
            Tool("closet_inspect",new{session,revision,board=groupId,choice=16},true);
            Require(desk.BoardId==groupId && desk.Board.Length==15,"Invalid requests keep the original board");
            Tool("closet_inspect",new{session,revision,board=groupId,choice=15});
            Tool("closet_options",new{session,revision,board=groupId,choice=15,id=items[14].Id});
            Tool("closet_configure",new{session,revision,board=groupId,choice=15,title="Last card"});
            revision=desk.Revision;
            Require(Tool("closet_status",new{})["proposals"]!.AsArray().Count==15 && desk.Board[14].Title=="Last card","Last proposal stays addressable");
            var looks=new[]{new{title="Winter",reason="Festive knit",items=new[]{new{id=sample.Id,slot="body"},new{id=items[5].Id,slot="feet"}}},
                new{title="Cosy",reason="A soft hoodie",items=new[]{new{id=items[4].Id,slot="body"},new{id=items[9].Id,slot="feet"}}}};
            var board=Tool("closet_propose",new{session,revision,outfits=looks});
            Require(desk.Board.Length==2 && !host.Trying && host.Keeps==0,"Real stdin to proposal");
            revision=board["revision"]!.GetValue<long>();
            var id=board["board"]!.GetValue<int>();
            object OrderChange(string mode)=>new {session,revision,board=id,choice=1,changes=new[]{new{slot="body",priority=mode}}};
            var closed=Tool("closet_inspect",new{session,revision,board=id,choice=1});
            Require(closed["priorities"]==null && !state["access"]!["priorities"]!.GetValue<bool>(),"Priority sharing starts off");
            Tool("closet_configure",OrderChange("front"),true);
            link.PriorityPermission(true);
            Tool("closet_configure",OrderChange("front"),true);
            revision=desk.Revision;
            Require(Tool("closet_status",new{})["access"]!["priorities"]!.GetValue<bool>(),"Explicit per-connection priority grant");
            host.PrioritiesByMod[items[8].Key.Mod]=new(true,1521);
            desk.Preferences.Priorities.Protected.Add(sample.Key.Mod);
            Tool("closet_configure",OrderChange("front"),true);
            desk.Preferences.Priorities.Protected.Clear();
            desk.Preferences.Priorities.Defaults[sample.Key.Mod]=new("exact",1250);
            Tool("closet_configure",OrderChange("back"),true);
            desk.Preferences.Priorities.Defaults.Clear();
            Tool("closet_configure",OrderChange("exact"),true);
            Tool("closet_configure",new{session,revision,board=id,choice=1,changes=new[]{new{slot="body",priority=1900}}},true);
            var proposed=Tool("closet_configure",OrderChange("front"));
            revision=proposed["revision"]!.GetValue<long>();
            var plan=Tool("closet_inspect",new{session,revision,board=id,choice=1})["priorities"]!;
            Require(plan["mods"]![0]!["proposed"]!.GetValue<int>()==1990 && !plan.ToString().Contains("private-test") &&
                !plan.ToString().Contains(items[8].Name) && !host.Trying && desk.History.Entries[0].Priorities[sample.Key.Mod].Mode=="front",
                "Safe priority hints and history with no automatic try-on or external identities");
            var inherited=Tool("closet_configure",OrderChange("default"));
            revision=inherited["revision"]!.GetValue<long>();
            Require(desk.Board[0].Priorities.Count==0,"Default removes only this proposal override");
            host.PrioritiesByMod.Clear();
            host.Groups=[new(){Group="Lace",Choices=["Pearl","Silk"],Multi=false,On=["Silk"]},
                new(){Group="Ribbons",Choices=["Bow","Trim"],Multi=true}];
            host.Versions=[new(10398,"Spotted Spencer",131306),new(9283,"Best Man's Jacket",65770)];
            host.Restrictions[9283]=new(2,0);
            host.Dyes=[new(7,"Pearl",0xF9EEE1,false),new(15,"Orchid",0xA49AC7,false)];
            var options=Tool("closet_options",new{session,revision,id=sample.Id,board=id,choice=1});
            Require(options["groups"]!.AsArray().Count==2 && options["versions"]![1]!["variant"]!.GetValue<int>()==1 &&
                !options.ToString().Contains("private-test"),"Read safe group numbers and item versions");
            var dyes=Tool("closet_palette",new{session,revision,query="Orchid"});
            Require(dyes["dyes"]!.AsArray().Count==1 && dyes["themes"]!.AsArray().Count>0,"List dye channels and coordinated themes");
            Tool("closet_configure",new{session,revision,board=id,choice=1,changes=new[]{new{slot="body",version=9}}},true);
            Tool("closet_configure",new{session,revision,board=id,choice=1,changes=new[]{new{slot="body",options=new[]{new{group=1,values=new[]{1,2}}}}}},true);
            var configured=Tool("closet_configure",new{session,revision,board=id,choice=1,changes=new[]{new{slot="body",version=2,
                options=new[]{new{group=1,values=new[]{1}},new{group=2,values=new[]{1,2}}},dyes=new{first=7,second=15}}}});
            revision=configured["revision"]!.GetValue<long>();
            var review = Tool("closet_inspect",new{session,revision,board=id,choice=1});
            Require(review["items"]![0]!["channels"]!.GetValue<int>()==2 && !review["visualCheck"]!.GetValue<bool>(),
                "Inspect exact channels without claiming visual fit");
            Require(desk.Board[0].BaseItems[1]==9283 && desk.Board[0].Options[sample.Key.Mod]["Ribbons"].Length==2 &&
                desk.History.Entries[0].Dyes[1]==new DyePair(7,15) && !host.Trying,
                "Refine a proposal and history together without trying it on");
            Tool("closet_configure",new{session,revision,board=id,choice=1,changes=new[]{new{slot="body",dyes=new{first=199}}}},true);
            Tool("closet_preview",new{session,revision,board=id,choice=1},true);
            link.Permissions(true,true);
            Tool("closet_preview",new{session,revision,board=id,choice=1},true);
            revision=Tool("closet_status",new{})["revision"]!.GetValue<long>();
            var images=Tool("closet_photos",new{session,revision,ids=new[]{sample.Id}});
            var red=Tool("closet_search",new{session,revision,color="red"});
            Require(red["total"]!.GetValue<int>()==1 && red["items"]![0]!["previewColors"]![0]!["hex"]!.ToString()=="#BB2211",
                "Color matching with permission");
            Tool("closet_search",new{session,revision,color="unrecognized"},true);
            Require(images["content"]![1]!["type"]!.ToString()=="image" && images["content"]![1]!["mimeType"]!.ToString()=="image/png","MCP photo blocks");
            Tool("closet_photos",new{session,revision,ids=new[]{"../../bad"}},true);
            desk.Sync([new(1,sample.Key,sample.Name,false)]);
            desk.ToggleLock(1);
            revision=desk.Revision;
            var worn=Tool("closet_status",new{})["wearing"]![0]!;
            Require(worn["locked"]!.GetValue<bool>() && worn["photo"]!.GetValue<bool>(),"Inspect locked garment for styling");
            Tool("closet_photos",new{session,revision,ids=new[]{sample.Id}});
            Tool("closet_preview",new{session,revision,board=id,choice=1},true);
            Tool("closet_configure",new{session,revision,board=id,choice=1,changes=new[]{new{slot="body",version=1}}},true);
            Require(!host.Trying,"Cannot replace inspected locked piece");
            desk.ToggleLock(1);
            revision=desk.Revision;
            Tool("closet_preview",new{session,revision,board=id+1,choice=1},true);
            var preview=Tool("closet_preview",new{session,revision,board=id,choice=2});
            Require(host.Previews==1 && desk.Selected==1 && desk.RemotePreview && host.Trying,"Second outfit requested");
            var selected=Tool("closet_status",new{})["proposals"]![1]!;
            Require(selected["choice"]!.GetValue<int>()==2 && selected["selected"]!.GetValue<bool>() &&
                selected["trying"]!.GetValue<bool>() && selected["outfit"]!["title"]!.ToString()=="Cosy","Follow-up refers to B");
            Tool("closet_revert",new{session,revision},true);
            revision=preview["revision"]!.GetValue<long>();
            Thread.Sleep(925);
            var revised=Tool("closet_configure",new{session,revision,board=id,choice=2,
                changes=new[]{new{slot="body",version=2,dyes=new{first=7},priority="front"}}});
            revision=revised["revision"]!.GetValue<long>();
            Require(desk.RemotePreview && host.Previews==2 && desk.PreviewSettings!.Dyes[1].First==7,"Reversible remote refinement");
            host.VisibleSources[1]="outside-private";
            host.Missing="base_visible";
            var report=Tool("closet_inspect",new{session,revision,board=id,choice=2})["priorities"]!;
            Require(report["mods"]![0]!["suggestion"]!.ToString()=="check_version_or_toggles" &&
                report.ToString().Contains("external") && !report.ToString().Contains("outside-private") &&
                desk.PreviewSettings!.Priorities[items[4].Key.Mod].Mode=="front","Observed external mod is anonymized and base issue avoids escalating priorities");
            host.VisibleSources.Clear();
            host.Missing=null;
            Tool("closet_revert",new{session,revision});
            Require(!desk.HasPreview && host.Puts==1,"Revert assistant preview");
            desk.Try(desk.Board[0]);
            revision=desk.Revision;
            Tool("closet_configure",new{session,revision,board=id,choice=1,palette="none"},true);
            Tool("closet_revert",new{session,revision},true);
            link.Stop();
            Require(host.Trying && host.Puts==1,"Stop preserves manual preview");
            desk.Revert();
            Require(link.Start(pipe),"Restart");
            Tool("closet_search",new{session,revision=desk.Revision},true);
            state=Tool("closet_status",new{});
            Require(state["session"]!.ToString()!=session && !link.AllowPhotos && !link.AllowPreview && !link.AllowPriority,"Fresh lease");
            link.Permissions(false,true);
            Require(state["proposals"]!.AsArray().Count==0 && state["board"]!.GetValue<int>()==0,"No cross-session proposals");
            session=state["session"]!.ToString();
            revision=desk.Revision;
            Tool("closet_preview",new{session,revision,board=id,choice=1},true);
            board=Tool("closet_propose",new{session,revision,outfits=looks});
            Tool("closet_preview",new{session,revision=desk.Revision,board=board["board"]!.GetValue<int>(),choice=1});
            link.Permissions(false,false);
            Require(!host.Trying && !desk.RemotePreview && host.Puts==3,"Revocation restores assistant preview");
            var otherPlugin=new SharedAssistantTests();
            otherPlugin.Run(Tool,desk,host,link,session);
#if WITH_FORMA
            using (var editor=new Forma.Tests.PairedEditor(Path.Combine(root,"paired-chat")))
            {
                editor.Connect();
                host.Forma=new FormaBridge(editor.Dispatch);
                frame=editor.Frame;
                link.ShareForma(true,true,true);
                revision=desk.Revision;
                string draft=editor.Draft;
                var forms=Tool("closet_shapes",new{session,revision});
                Require(forms["shapes"]![0]!["name"]!.ToString()=="Moonlight","Actual Forma catalog");
                var controls=Tool("closet_designer",new{session,revision,action="controls"})["editor"]!;
                var editorSession=controls["session"]!.ToString();
                var editorRevision=controls["revision"]!.ToString();
                var input=new{session,revision,editorSession,editorRevision,action="preview",edit=new{title="Study",sliders=new{hips=.12}}};
                var result=Tool("closet_designer",input)["editor"]!;
                Require(editor.Draft!=draft && result["pending"]!.GetValue<bool>(),"Combined assistant created a real preview layer");
                Tool("closet_designer",input,true);
                var status=Tool("closet_designer",new{session,revision,action="status"})["editor"]!;
                Require(status["ready"]!.GetValue<bool>() && status["canUndoChat"]!.GetValue<bool>(),"Temporary preview settled");
                Tool("closet_designer",new{session,revision,editorSession,editorRevision=status["revision"]!.ToString(),action="undo"});
                Require(editor.Draft==draft && editor.ProfileIntact,"Assistant undo across assemblies");
                var shot=Tool("closet_view",new{session,revision,angle="back"});
                Require(shot["content"]![1]!["mimeType"]!.ToString()=="image/jpeg" && editor.Pictures==1 && editor.Restores==1,
                    "Real Forma camera ticket, simulated JPEG, exactly one restore");
                for(int i=0;i<70;++i) editor.Frame();
                Tool("closet_view",new{session,revision,scope="face",angle="back"},true);
                Tool("closet_view",new{session,revision,scope="face",angle="front",feature="eyes"});
                Require(editor.Pictures==2 && editor.Restores==2 && link.StudioViews.Count==0,
                    "Face detail inspection is separate from local Studio pictures");
                frame=null;
            }
#endif
            Require(host.Keeps==0 && host.Undos==0 && host.Saves==saves,"No remote persistence");
            link.Stop();
            Require(!link.AllowShapes && !link.AllowDesign && !link.AllowViews,"No pairing permissions after disconnect");
#if WITH_FORMA
            using (var localPeer=new Forma.Tests.PairedEditor(Path.Combine(root,"local-pins")))
            {
                localPeer.Connect();
                host.Forma=new FormaBridge(localPeer.Dispatch);
                Require(desk.Try(Fixture.Choices(items)[0])==null,"Local manual preview");
                foreach (var angle in new[]{"front","left","back","right"})
                {
                    for(int i=0;i<70;++i) localPeer.Frame();
                    link.PinStudioView(desk.PreviewSettings!,angle);
                    for(int i=0;link.Capturing && i<120;++i)
                    {
                        localPeer.Frame();
                        link.Update();
                        Thread.Sleep(4);
                    }
                    Require(!link.Capturing && link.StudioError==null && link.StudioViews.Last().Angle==angle,
                        "Manual comparison without a Closet chat "+angle);
                }
                Require(!link.Listening && link.StudioViews.Count==3 && link.StudioViews[0].Angle=="left" &&
                    localPeer.Restores==4 && localPeer.ProfileIntact,"Private comparison rolls over at three");
                for(int i=0;i<70;++i)localPeer.Frame();
                link.InspectAngles(desk.PreviewSettings!);
                for(int i=0;link.Capturing && i<2000;++i)
                {
                    localPeer.Frame();
                    link.Update();
                    Thread.Sleep(4);
                }
                Require(!link.Capturing && link.StudioError==null && link.StudioViews.Select(x=>x.Angle).SequenceEqual(["front","left","back"]) &&
                    localPeer.Restores==7 && localPeer.ProfileIntact,"Angle set restores the camera after every requested view");
                localPeer.Connect();
                host.Forma.Status(true);
                link.Update();
                Require(link.StudioViews.Count==0,"Changing Forma view permission clears private comparisons");
                desk.Revert();
            }
#endif
            Tool("closet_status",new{},true);
        }
        finally
        {
            child.StandardInput.Close();
            if (!child.WaitForExit(6000)) child.Kill();
            var error=stderr.GetAwaiter().GetResult();
            if(error.Length>0) Console.Error.WriteLine(error);
        }
        Require(child.ExitCode==0 && stderr.Result.Length==0,"Clean stdio exit");
        Console.WriteLine($"PASS {Checks-initial} checks, {rpc} RPC calls, real isolated local pipe, MCP and workspace creation");
    }
}
