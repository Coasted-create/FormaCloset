using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FormaCloset.Connection;
using static LogicTests;

/// <summary>Optional local discovery check. Does not send a chat, start a model or access user settings.</summary>
internal static class ClientTests
{
    internal static async Task Run(string root)
    {
        if(Directory.GetFileSystemEntries(root).Length>0) throw new IOException("Expected a fresh test directory.");
        var tools=AssistantTools.Find();
        string shell=tools.Shell ?? throw new InvalidOperationException("PowerShell 7 needed");
        var testPipe="FormaCloset.Tests."+Guid.NewGuid().ToString("N");
        var desk=Fixture.Create(out var host);
        using var link=new StylistLink(desk);
        Require(link.Start(testPipe),"The local client test requires Windows named pipes");
        string Project(AssistantApp app)
        {
            string path=AssistantWorkspace.Prepare(app,shell,Path.Combine(root,"assistant"));
            string script=Path.Combine(path,"tools","ClosetChat.ps1");
            var test=File.ReadAllText(script).Replace("FormaCloset.Stylist.v1",testPipe);
            Require(!test.Contains("FormaCloset.Stylist.v1"),"Disconnected test script");
            File.WriteAllText(script,test);
            return path;
        }
        var codex=Project(AssistantApp.Codex);
        var claude=Project(AssistantApp.ClaudeCode);
        var codexHome=Directory.CreateDirectory(Path.Combine(root,"client-codex")).FullName;
        var claudeHome=Directory.CreateDirectory(Path.Combine(root,"client-claude")).FullName;
        File.WriteAllText(Path.Combine(codexHome,"config.toml"),
            "[analytics]\nenabled = false\n[projects."+JsonSerializer.Serialize(codex)+"]\ntrust_level = \"trusted\"\n");
        Process Start(string file,string workingDirectory,params string[] args)
        {
            var info=new ProcessStartInfo(file){
                WorkingDirectory=workingDirectory,CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),
                StandardOutputEncoding=new UTF8Encoding(false)
            };
            foreach(string k in info.Environment.Keys.ToArray())
                if (new[]{"OPENAI_","ANTHROPIC_","CLAUDE_","CODEX_","OTEL_"}.Any(p=>k.StartsWith(p,StringComparison.OrdinalIgnoreCase)))
                    info.Environment.Remove(k);
            info.Environment["CODEX_HOME"]=codexHome;
            info.Environment["CLAUDE_CONFIG_DIR"]=claudeHome;
            foreach(string key in new[]{"CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC","DISABLE_AUTOUPDATER","DISABLE_TELEMETRY","DISABLE_ERROR_REPORTING"})
                info.Environment[key]="1";
            info.Environment["OTEL_SDK_DISABLED"]="true";
            foreach(string a in args) info.ArgumentList.Add(a);
            return Process.Start(info) ?? throw new IOException("CLI failed to start.");
        }
        var codexCli=tools.CodexCli ?? throw new IOException("Codex CLI required.");
        if(Path.GetExtension(codexCli).Equals(".cmd",StringComparison.OrdinalIgnoreCase))
        {
            string vendor=Path.Combine(Path.GetDirectoryName(codexCli)!,"node_modules","@openai","codex");
            codexCli=Directory.GetFiles(vendor,"codex.exe",SearchOption.AllDirectories)
                .First(s=>s.Contains("x86_64-pc-windows-msvc"));
        }
        using(var app=Start(codexCli,codex,"app-server","--stdio"))
        {
            var log=app.StandardError.ReadToEndAsync();
            var token=new CancellationTokenSource(40000);
            async Task<JsonNode> Call(int id,string method,object p)
            {
                await app.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{jsonrpc="2.0",method,id,@params=p}));
                while (true)
                {
                    var pending=app.StandardOutput.ReadLineAsync(token.Token).AsTask();
                    while(!pending.IsCompleted) { link.Update(); await Task.Delay(6,token.Token); }
                    var line=await pending ?? throw new IOException("Lost Codex server.");
                    var value=JsonNode.Parse(line)!;
                    if(value["id"]?.ToString()!=id.ToString()) continue;
                    return value["result"] ?? throw new InvalidOperationException(value["error"]?.ToString());
                }
            }
            try
            {
                await Call(1,"initialize",new {clientInfo=new{name="closet_smoke",title="Forma Closet test",version="1.0.0"},
                    capabilities=new{experimentalApi=true}});
                await app.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","method":"initialized"}""");
                var testThread=await Call(2,"thread/start",new{ephemeral=true,cwd=codex,sandbox="read-only",approvalPolicy="never"});
                var threadId=testThread["thread"]!["id"]!.ToString();
                var list=await Call(3,"mcpServerStatus/list",new{serverName="forma_closet",threadId,detail="toolsAndAuthOnly"});
                var server=list["data"]!.AsArray().SingleOrDefault(x=>x!["name"]?.ToString()=="forma_closet");
                var names=server?["tools"]?.AsObject().Select(x=>x.Key).ToArray() ?? [];
                Require(names.Length==16 && names.Contains("closet_status") && names.Contains("closet_propose") &&
                    names.Contains("closet_view") && names.Contains("closet_configure") && names.Contains("closet_designer") &&
                    names.Contains("closet_preview") && !names.Contains("closet_keep"),"Expected 16 tools in Codex, saw "+names.Length);
                Console.WriteLine("PASS Codex app-server discovered all 16 tools from an isolated project");
                async Task<JsonNode> RunTool(int id,string tool,object arguments)
                {
                    var reply=await Call(id,"mcpServer/tool/call",new{server="forma_closet",threadId,tool,arguments});
                    var text=reply["content"]![0]!["text"]!.ToString();
                    Require(reply["isError"]?.GetValue<bool>()!=true,"Codex call failed "+text[..Math.Min(text.Length,140)]);
                    return JsonNode.Parse(text)!;
                }
                var status=await RunTool(4,"closet_status",new{});
                string session=status["session"]!.ToString();
                long revision=status["revision"]!.GetValue<long>();
                var results=await RunTool(5,"closet_search",new{session,revision,query="sweater"});
                string item=results["items"]![0]!["id"]!.ToString();
                var proposal=await RunTool(6,"closet_propose",new {session,revision,outfits=new[]{
                    new{title="Winter",reason="Test the festive knit.",items=new[]{new{id=item,slot="body"}}}}});
                Require(proposal["state"]!.ToString()=="choices_shown" && desk.Selection?.Title=="Winter" &&
                    host.Keeps+host.Previews+host.Saves==0,"Codex end-to-end proposal");
                var board=proposal["board"]!.GetValue<int>();
                revision=proposal["revision"]!.GetValue<long>();
                host.Groups=[new(){Group="Lace",Choices=["White","Black"],On=["White"]}];
                var groups=await RunTool(7,"closet_options",new{session,revision,id=item,board,choice=1});
                Require(groups["groupCount"]!.GetValue<int>()==1,"Codex reads eligible settings");
                var configured=await RunTool(8,"closet_configure",new{session,revision,board,choice=1,
                    changes=new[]{new{slot="body",options=new[]{new{group=1,values=new[]{2}}}}}});
                Require(configured["state"]!.ToString()=="choice_updated" && desk.Selection!.Options.Values.Single()["Lace"].Single()=="Black"
                    && host.Keeps+host.Previews+host.Saves==0,"Codex changes the requested option on a proposal");
                Console.WriteLine("PASS real Codex calls for status, search, proposal, options and configuration using the simulated character");
            }
            finally
            {
                app.StandardInput.Close();
                if(!app.WaitForExit(3500)) app.Kill(true);
                token.Dispose();
                _=await log;
            }
        }
        string code=tools.ClaudeCli ?? throw new IOException("Claude Code required.");
        async Task<string> Claude(string cwd,params string[] args)
        {
            using var check=Start(code,cwd,args);
            check.StandardInput.Close();
            var output=check.StandardOutput.ReadToEndAsync();
            var errors=check.StandardError.ReadToEndAsync();
            if(!check.WaitForExit(25000)) { check.Kill(true); throw new TimeoutException("Claude discovery timeout"); }
            var result=await output;
            string error=await errors;
            Require(check.ExitCode==0,"Claude failed "+error[..Math.Min(error.Length,180)]);
            return result;
        }
        var result=await Claude(claude,"mcp","get","forma_closet");
        Require(result.Contains("ClosetMcp.ps1") && (result.Contains("Pending approval") || result.Contains("Connected")),
            "Claude did not recognize the project configuration");
        Console.WriteLine("PASS Claude Code reads the generated .mcp.json project server");
        // Test an explicit registration in a different, disposable project. Leave the wizard project's approval untouched.
        var disposable=Directory.CreateDirectory(Path.Combine(root,"health-check")).FullName;
        var spec=JsonNode.Parse(File.ReadAllText(Path.Combine(claude,".mcp.json")))!["mcpServers"]!["forma_closet"]!;
        await Claude(disposable,"mcp","add-json","--scope","local","closet_test",spec.ToJsonString());
        var health=await Claude(disposable,"mcp","get","closet_test");
        Require(health.Contains("Connected") && health.Contains("ClosetMcp.ps1"),
            "Claude health check failed. "+health.Split('\n').FirstOrDefault(s=>s.Contains("Status:")));
        Console.WriteLine("PASS Claude Code MCP health check, isolated project and settings");
    }
}
