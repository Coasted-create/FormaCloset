using System.Text.Json;
using System.Text.Json.Nodes;
using FormaCloset.Styling;
using FormaCloset.Wear;

namespace FormaCloset.Connection;

internal readonly record struct FormaAccess(bool Available, bool Shapes, bool Active, bool Views, bool Angles, bool Edits,
    bool Face, bool FaceAngles, bool Features, string? ViewGrant,bool Fit=false,bool Scan=false);
internal sealed class FormaBridge(Func<string,string> invoke)
{
    private string? _lease;
    private LinkedShape? _shape;
    private OutfitFit _fit;
    private long _nextRefresh;
    private long _nextStatus;
    private FormaAccess _status;
    internal bool Linked => _lease!=null;
    internal string[] Models { get; private set; }=[];

    internal JsonObject Call(object request)
    {
        try
        {
            var text=invoke(JsonSerializer.Serialize(request));
            if (text.Length is > 0 and <= 524288 && JsonNode.Parse(text) is JsonObject result &&
                result["ok"] is JsonValue v && v.TryGetValue<bool>(out _)) return result;
        }
        catch (Exception) { }
        return new JsonObject { ["ok"]=false, ["error"]="forma_unavailable" };
    }
    private static bool Yes(JsonObject obj,string key) =>
        obj[key] is JsonValue v && v.TryGetValue<bool>(out var value) && value;

    internal FormaAccess Status(bool force=false)
    {
        if (!force && Environment.TickCount64 < _nextStatus) return _status;
        _nextStatus = Environment.TickCount64+1000;
        var state=Call(new{op="status"});
        Models=Yes(state,"ok") && state["protocol"]?.ToString()=="1" && Yes(state,"shapes") && Yes(state,"editor") &&
            state["models"] is JsonArray {Count:<=32} models
            ? Detect.BodyMods.All.Select(m=>m.Name).Where(name=>models.Any(x=>x?.ToString()==name)).ToArray()
            : [];
        return _status = Yes(state,"ok") && state["protocol"]?.ToString()=="1"
            ? new(true,Yes(state,"shapes"),Yes(state,"editor"),Yes(state,"body"),Yes(state,"angles"),Yes(state,"edits"),
                Yes(state,"face"),Yes(state,"faceAngles"),Yes(state,"features"),state["viewGrant"]?.ToString(),Yes(state,"fit"),Yes(state,"scan"))
            : default;
    }

    internal LinkedShape[] Catalog()
    {
        if (!Status().Shapes) return [];
        var raw=Call(new{op="list"});
        if (raw["items"] is not JsonArray list || list.Count>1000) return [];
        var items=new List<LinkedShape>();
        foreach(var entry in list.OfType<JsonObject>())
            if (Guid.TryParseExact(entry["id"]?.ToString(),"N",out var id) && id!=Guid.Empty &&
                int.TryParse(entry["revision"]?.ToString(),out var version) && version>0 && entry["name"]?.ToString() is {Length:>0} name)
                items.Add(new(id,version,Words.Plain(name,88)));
        return items.ToArray();
    }

    internal string? Inspect(LinkedShape shape)
    {
        if (!Status().Shapes) return "shapes_disabled";
        var reply=Call(new{op="inspect",id=shape.Id.ToString("N"),revision=shape.Revision});
        if (Yes(reply,"ok")) return Yes(reply,"checked") ? null : "rig_pending";
        return reply["error"]?.ToString() switch
        {
            "invalid_rig" => "invalid_rig",
            "stale_shape" => "stale_shape",
            "incompatible_shape" => "incompatible_shape",
            "shapes_disabled" => "shapes_disabled",
            _ => "forma_unavailable"
        };
    }

    internal string? Begin(LinkedShape? shape,OutfitFit fit=default)
    {
        if (shape==null && fit==default) { End(); return null; }
        if (!fit.Valid)return "invalid_fit";
        if (fit!=default && !Status().Fit)return "fit_disabled";
        if (_lease!=null && _shape==shape && _fit==fit) return Refresh(true) ? null : "lease_lost";
        var reply=fit==default?Call(new{op="preview", id=shape!.Id.ToString("N"),revision=shape.Revision,lease=_lease})
            :Call(new{op="previewFit",id=shape?.Id.ToString("N"),revision=shape?.Revision,lease=_lease,fit=fit.Controls});
        if (!Yes(reply,"ok") || !Guid.TryParseExact(reply["lease"]?.ToString(),"N",out var lease))
            return reply["error"]?.ToString() ?? "forma_unavailable";
        _shape=shape;
        _fit=fit;
        _lease=lease.ToString("N");
        _nextRefresh=Environment.TickCount64+1500;
        return null;
    }

    internal string? StartScan()
    {
        if(!Status(true).Scan)return null;
        var reply=Call(new{op="fitScan",lease=_lease});
        return Yes(reply,"ok") && Guid.TryParseExact(reply["ticket"]?.ToString(),"N",out var token)?token.ToString("N"):null;
    }

    internal string ReadScan(string ticket,out FitContact[] contacts)
    {
        contacts=[];
        var reply=Call(new{op="fitScan",lease=_lease,ticket});
        if(!Yes(reply,"ok"))return "unavailable";
        if(Yes(reply,"pending"))return "checking";
        if(reply["regions"] is not JsonArray {Count:<=50} regions ||
            !int.TryParse(reply["meshes"]?.ToString(),out var meshes) || meshes<2)return "unavailable";
        var list=new List<FitContact>();
        foreach(var entry in regions.OfType<JsonObject>())
        {
            string? area=entry["area"]?.ToString();
            if(area is not ("chest" or "hips" or "waist" or "thighs" or "tail") ||
                !int.TryParse(entry["slot"]?.ToString(),out var slot) || Slots.Bit(slot)==0 ||
                !int.TryParse(entry["points"]?.ToString(),out var points) || points is <1 or >5000000)return "unavailable";
            list.Add(new(slot,area,points));
        }
        contacts=list.ToArray();
        return Yes(reply,"limited")?"partial":"done";
    }

    internal bool Refresh(bool force=false)
    {
        if (!Linked) return false;
        if (!force && Environment.TickCount64 < _nextRefresh) return true;
        _nextRefresh=Environment.TickCount64+1500;
        if (Yes(Call(new{op="refresh",lease=_lease}),"ok")) return true;
        End();
        return false;
    }

    internal bool CanCommit(LinkedShape shape) => shape==_shape && Refresh(true);
    internal bool Commit(LinkedShape shape,JournalEntry entry)
    {
        if (!CanCommit(shape)) return false;
        var reply=Call(new{op="commit",lease=_lease});
        if (!Yes(reply,"ok")) return false;
        _lease=null;
        _shape=null;
        _fit=default;
        entry.ShapeAfter=shape;
        if (Guid.TryParseExact(reply["previous"]?.ToString(),"N",out var before) &&
            int.TryParse(reply["previousRevision"]?.ToString(),out var revision))
            entry.ShapeBefore=new(before,revision,"");
        return true;
    }

    internal bool Undo(JournalEntry entry,bool check)
    {
        if (entry.ShapeAfter is not { } expected) return true;
        return !Linked && Yes(Call(new{ op=check?"checkUndo":"undo", id=expected.Id.ToString("N"), revision=expected.Revision,
            previous=entry.ShapeBefore?.Id.ToString("N"), previousRevision=entry.ShapeBefore?.Revision }),"ok");
    }

    internal void End()
    {
        if (_lease!=null) Call(new{op="release",lease=_lease});
        _lease=null;
        _shape=null;
        _fit=default;
        _nextStatus=0;
    }
}
