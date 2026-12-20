using System.Text.Json;
using System.Text.Json.Nodes;
using FormaCloset.Connection;
using FormaCloset.Styling;
using static LogicTests;

// Deterministic peer behind the real pipe, MCP client and framework pump.
internal sealed class SharedAssistantTests
{
    private readonly string _session=Guid.NewGuid().ToString("N"), _rev=Guid.NewGuid().ToString("N");
    private readonly string _id=Guid.NewGuid().ToString("N");
    private JsonNode? _pending;
    private int _submits, _cancels;
    internal string Peer(string line)
    {
        var request=JsonNode.Parse(line)!;
        string Result(object data)=>JsonSerializer.Serialize(data);
        switch (request["op"]!.ToString())
        {
            case "status": return Result(new{ok=true,protocol=1,editor=true,shapes=true,body=true,edits=true,angles=true,viewGrant=_session});
            case "inspect": return Result(new{ok=true,@checked=true});
            case "list": return Result(new{ok=true,items=new[]{new{id=_id,revision=3,name="Moonlight"}}});
            case "submit":
                _pending=request["request"]!;
                _submits++;
                return Result(new{ok=true,job="job1"});
            case "cancel": case "abort":
                _cancels++;
                return Result(new{ok=true});
            case "poll":
                if (_pending==null) break;
                var data=_pending;
                _pending=null;
                object result=data["op"]!.ToString() switch
                {
                    "status" or "controls"=>new{ok=true,views="face+body",viewReady=true,session=_session,revision=_rev},
                    "view" when data["scope"]!.ToString()=="body" && data["angle"]!.ToString()=="left"
                        =>new{ok=true,pending=true,ticket="picture"},
                    "image" when data["ticket"]!.ToString()=="picture"=>new{ok=true,session=_session,revision=_rev,
                        scope="body",angle="left",mime="image/jpeg",jpeg=Convert.ToBase64String([255,216,255,1,2,255,217])},
                    "preview" when data["edit"]!["sliders"]!["nose"]!.GetValue<double>()==.1 &&
                        data["session"]!.ToString()==_session && data["revision"]!.ToString()==_rev=>new{ok=true,pending=true},
                    _=>new{ok=false,error="invalid"}
                };
                return Result(new{ok=true,result});
        }
        return Result(new{ok=false,error="wrong_operation"});
    }

    internal void Run(Func<string,object,bool,JsonNode> tool,OutfitDesk desk,Room host,StylistLink link,string session)
    {
        host.Forma=new FormaBridge(Peer);
        long revision=desk.Revision;
        tool("closet_view",new{session,revision,angle="left"},true);
        tool("closet_designer",new{session,revision,action="controls"},true);
        tool("closet_shapes",new{session,revision},true);
        Require(_submits==0,"No requests without explicit access");
        link.ShareForma(true,true,true);
        revision=desk.Revision;
        var shapes=tool("closet_shapes",new{session,revision},false);
        Require(shapes["shapes"]![0]!["id"]!.ToString()==_id,"Paired shape catalog");
        var controls=tool("closet_designer",new{session,revision,action="controls"},false)["editor"]!;
        Require(controls["session"]!.ToString()==_session && controls["revision"]!.ToString()==_rev,"Separate editor tokens");
        tool("closet_designer",new{session,revision,action="preview",editorSession=_session,editorRevision=_rev,
            edit=new{title="Subtle",sliders=new{nose=2}}},true);
        var edit=tool("closet_designer",new{session,revision,action="preview",editorSession=_session,editorRevision=_rev,
            edit=new{title="Subtle",sliders=new{nose=.1}}},false);
        Require(edit["editor"]!["pending"]!.GetValue<bool>() && _submits==2,"Only bounded editor requests forwarded");
        var shot=tool("closet_view",new{session,revision,angle="left"},false);
        Require(shot["content"]![1]!["mimeType"]!.ToString()=="image/jpeg" && _submits==5,"Body view from ticket delivered via MCP");
        var board=tool("closet_recall",new{session,revision,number=1},false)["board"]!.GetValue<int>();
        revision=desk.Revision;
        tool("closet_configure",new{session,revision,board,choice=1,shape=_id,shapeRevision=2},true);
        tool("closet_configure",new{session,revision,board,choice=1,shape=_id,shapeRevision=3},false);
        Require(desk.Board.Single().Shape?.Id.ToString("N")==_id && !desk.HasPreview,"Linked shape stays a proposal");
        revision=desk.Revision;
        var waiting=link.Handle(JsonSerializer.Serialize(new{tool="closet_view",arguments=new{session,revision,angle="left"}}));
        link.Update();
        link.Update();
        link.ShareForma(false,false,false);
        Require(waiting.IsCompletedSuccessfully && waiting.Result.Contains("permissions_changed") && _cancels>0,
            "Cancelling a pending crop releases its ticket");
        revision=desk.Revision;
        var hidden=tool("closet_status",new{},false);
        Require(!hidden.ToString().Contains("Moonlight"),"Names hidden after revocation");
        tool("closet_configure",new{session,revision,board,choice=1,title="Change"},true);
    }
}
