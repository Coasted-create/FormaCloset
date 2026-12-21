using System.Text.Json;
using System.Text.Json.Nodes;
using FormaCloset.Styling;

namespace FormaCloset.Connection;

internal sealed partial class StylistLink
{
    internal bool AllowShapes { get; private set; }
    internal bool AllowViews { get; private set; }
    internal bool AllowDesign { get; private set; }
    internal FormaAccess Forma => _desk.Room.Forma?.Status() ?? default;

    internal void ShareForma(bool shapes, bool views, bool design)
    {
        if (!Listening || (shapes,views,design)==(AllowShapes,AllowViews,AllowDesign)) return;
        (AllowShapes,AllowViews,AllowDesign)=(shapes,views,design);
        CancelRelay("permissions_changed");
        ClearEvidence();
        if(_desk.RemotePreview && _desk.Preview is { } look &&
            (!shapes && look.RequiresForma || !design && look.Fit!=default))_desk.Revert(true);
        _desk.Changed();
    }

    private sealed class Relay(FormaBridge bridge,long revision,string? angle)
    {
        internal readonly FormaBridge Bridge=bridge;
        internal readonly long Revision=revision;
        internal readonly string? Angle=angle;
        internal string Scope="body";
        internal string? Feature;
        internal LocalShot? Local;
        internal readonly long Deadline=Environment.TickCount64+(angle==null ? 2450 : 11000);
        internal readonly TaskCompletionSource<string> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal string? Job,Ticket,Session,Document;
        internal Task? Disconnected;
        internal long ReadAt;
        internal bool Send(object data)
        {
            var result=Bridge.Call(new{op="submit",request=data});
            Job=result["job"]?.ToString();
            return Job!=null;
        }
    }

    private Relay? _relay;

    private void CancelRelay(string error)
    {
        if (_relay is not { } r) return;
        _relay=null;
        if (r.Job!=null) r.Bridge.Call(new{op="cancel",job=r.Job});
        if (r.Ticket!=null) r.Bridge.Call(new{op="abort",session=r.Session,ticket=r.Ticket});
        if (r.Local!=null) StudioError=error;
        r.Reply.TrySetResult(Bad(error));
    }

    private Task<string> StartRelay(JsonElement a,bool picture)
    {
        static Task<string> Error(string key)=>Task.FromResult(Bad(key));
        if (_relay!=null || _desk.Room.Busy || _desk.Room.Problem!="") return Error("busy");
        if (_desk.Room.Forma is not { } bridge) return Error("forma_unavailable");
        string? angle=null;
        object data;
        if (picture)
        {
            Only(a,"session","revision","scope","angle","feature");
            var scope=Read(a,"scope",4,"body");
            if (scope is not ("body" or "face")) return Error("invalid_scope");
            if (!AllowViews || !(scope=="face"?Forma.Face:Forma.Views)) return Error("character_views_disabled");
            angle=Read(a,"angle",12,"current");
            if (angle!="current" && !(scope=="face" ? Forma.FaceAngles : Forma.Angles)) return Error("angles_disabled");
            if (scope=="face" && angle.StartsWith("back",StringComparison.Ordinal)) return Error("invalid_angle");
            if (a.TryGetProperty("feature",out _) && (scope!="face" || !Forma.Features ||
                Read(a,"feature",12) is not ("eyes" or "lefteye" or "righteye" or "nose" or "lips" or "brows" or "chin")))
                return Error("features_disabled");
            if (angle is not ("current" or "front" or "frontleft" or "left" or "backleft" or "back" or "backright" or "right" or "frontright"))
                return Error("invalid_angle");
            data=new{op="status"};
        }
        else
        {
            Only(a,"session","revision","action","editorSession","editorRevision","edit");
            if (!AllowDesign || !Forma.Edits) return Error("designer_disabled");
            string op=Read(a,"action",12);
            if (op is "controls" or "status")
            {
                Only(a,"session","revision","action");
                data=new{op};
            }
            else
            {
                if (op is not ("preview" or "undo")) return Error("invalid_action");
                if (_desk.Preview?.RequiresForma==true) return Error("linked_shape_active");
                var session=Read(a,"editorSession",32);
                var revision=Read(a,"editorRevision",32);
                if (op=="undo")
                {
                    Only(a,"session","revision","action","editorSession","editorRevision");
                    data=new{op,session,revision};
                }
                else
                {
                    if (!a.TryGetProperty("edit",out var edit) || edit.ValueKind!=JsonValueKind.Object)
                        return Error("invalid_edit");
                    data=new{op,session,revision,edit};
                }
            }
        }
        var relay = new Relay(bridge,_desk.Revision,angle);
        if (picture)
        {
            relay.Scope=Read(a,"scope",4,"body");
            if (a.TryGetProperty("feature",out _)) relay.Feature=Read(a,"feature",12);
        }
        if (!relay.Send(data)) return Error("forma_unavailable");
        _relay=relay;
        return relay.Reply.Task;
    }

    // Only the framework thread communicates with Dalamud. The other plugin
    // processes the request at a safe draw frame under its own permissions.
    private void UpdateRelay()
    {
        if (_relay is not { } r) return;
        long now=Environment.TickCount64;
        if (now>r.Deadline || r.Revision!=_desk.Revision || _desk.Room.Busy || !_desk.Room.Ready ||
            _desk.Room.Problem!="" || (r.Local!=null ? !ValidLocal(r.Local) : !(r.Angle==null ? AllowDesign : AllowViews)))
        { CancelRelay("view_or_wardrobe_changed"); return; }
        try
        {
            if (r.Job==null)
            {
                if (now<r.ReadAt) return;
                if (!r.Send(new{op="image",session=r.Session,revision=r.Document,ticket=r.Ticket})) CancelRelay("view_interrupted");
                return;
            }
            var envelope=r.Bridge.Call(new{op="poll",job=r.Job});
            if ((bool?)envelope["pending"]==true) return;
            r.Job=null;
            if (envelope["result"] is not JsonObject result || (bool?)result["ok"]!=true)
            {
                var cause=envelope["result"]?["error"]?.ToString() ?? "forma_unavailable";
                CancelRelay(Words.Plain(cause,180));
                return;
            }
            if (r.Angle==null)
            {
                _relay=null;
                r.Reply.TrySetResult(Json(new {ok=true,revision=r.Revision,editor=result}));
                return;
            }
            if (r.Session==null)
            {
                if (!(result["views"]?.ToString()=="face+body" || r.Scope=="face" && result["views"]?.ToString()=="face") ||
                    (bool?)result["viewReady"]!=true)
                { CancelRelay("character_views_disabled"); return; }
                r.Session=result["session"]?.ToString();
                r.Document=result["revision"]?.ToString();
                var request = new JsonObject{ ["op"]="view",["session"]=r.Session,["revision"]=r.Document,["scope"]=r.Scope };
                if (r.Angle!="current") request["angle"]=r.Angle;
                if (r.Feature!=null) request["feature"]=r.Feature;
                if (!r.Send(request)) CancelRelay("camera_unavailable");
                return;
            }
            if ((bool?)result["pending"]==true)
            {
                r.Ticket??=result["ticket"]?.ToString();
                if (r.Ticket==null) { CancelRelay("view_interrupted"); return; }
                r.ReadAt=now+70;
                return;
            }
            if (result["mime"]?.ToString()!="image/jpeg" || result["scope"]?.ToString()!=r.Scope ||
                result["feature"]?.ToString()!=r.Feature || (result["angle"]?.ToString() ?? "current")!=r.Angle ||
                result["session"]?.ToString()!=r.Session || result["revision"]?.ToString()!=r.Document ||
                result["jpeg"]?.ToString() is not {Length:>=8 and <=240000} jpeg)
            { CancelRelay("invalid_image"); return; }
            if (r.Local is { } local)
            {
                RememberView(local,Convert.FromBase64String(jpeg));
                _relay=null;
                r.Reply.TrySetResult(Ack("captured"));
            }
            else
            {
                _relay=null;
                if(r.Scope=="body")Viewed(r.Angle);
                r.Reply.TrySetResult(Json(new{ok=true,revision=r.Revision,angle=r.Angle,scope=r.Scope,feature=r.Feature,mime="image/jpeg",jpeg}));
            }
        }
        catch (Exception) { CancelRelay("forma_unavailable"); }
    }

    private string Shapes(JsonElement a)
    {
        Only(a,"session","revision","offset");
        if (!AllowShapes || !Forma.Shapes) return Bad("shapes_disabled");
        var offset=Int(a,"offset",0,1000,0);
        var all=_desk.Room.Forma!.Catalog();
        return Json(new{ok=true,revision=_desk.Revision,total=all.Length,offset,
            shapes=all.Skip(offset).Take(40).Select(s=>new{id=s.Id.ToString("N"),revision=s.Revision,name=s.Name})});
    }

    private Ensemble[] EligibleSaved() => Prefs.Saved.Select(Ensemble.Restore).OfType<Ensemble>()
        .Where(l=>Index.Validate(l.Pieces,Prefs,_desk.Locks)==null && _desk.Draft.All(l.Pieces.Contains) &&
            (l.Fit==default || CanFit) && (l.Shape==null || AllowShapes && Forma.Shapes)).ToArray();

    private string Recall(JsonElement a)
    {
        Only(a,"session","revision","number");
        var number=Int(a,"number",1,250);
        if (EligibleSaved().ElementAtOrDefault(number-1) is not { } outfit) return Bad("unavailable_item");
        if (_desk.CheckSetup(outfit) is { } problem) return Bad(problem);
        if (_desk.Present([outfit],Origin.Assistant,false) is { } error) return Bad(error);
        _ownBoard=_desk.BoardId;
        return Ack("choices_shown");
    }
}
