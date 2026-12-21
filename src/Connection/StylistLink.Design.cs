using System.Text.Json;
using FormaCloset.Styling;

namespace FormaCloset.Connection;

internal sealed partial class StylistLink
{
    // Round-trip list positions under a wardrobe revision. Raw mod directory
    // names, file paths and free-form Penumbra writes never cross the pipe.
    private static string Display(string text) => text.IndexOfAny(['\\','/']) >= 0 ? "(option)" : Words.Plain(text,96);
    private string Inspect(JsonElement a)
    {
        Only(a,"session","revision","board","choice","scan");
        if (!CurrentBoard || _desk.BoardId != Int(a,"board",1,int.MaxValue)) return Bad("stale_board");
        int idx = Int(a,"choice",1,OutfitDesk.MaxSuggestions)-1;
        if (_desk.Board.ElementAtOrDefault(idx) is not { } look) return Bad("invalid_choice");
        if (Index.Validate(look.Pieces, Prefs, _desk.Locks) is { } issue) return Bad(issue);
        var trying = ReferenceEquals(_desk.Preview,look) && _desk.RemotePreview;
        if (ReferenceEquals(_desk.Preview,look) && !trying) return Bad("manual_preview_active");
        if(Flag(a,"scan"))
        {
            if(!trying || !AllowPreview || !_desk.CanKeep)return Bad("no_assistant_preview");
            if(_desk.ScanStatus!="checking" && !_desk.StartScan(AllowShapes && Forma.Shapes))return Bad("fit_unavailable");
        }
        return Json(new { ok=true, revision=_desk.Revision, busy=_desk.Room.Busy, trying,
            priorities=PriorityReport(look,trying),
            liveScan=trying && AllowShapes && Forma.Shapes ? _desk.ContactStatus:"idle",
            intersections=trying && AllowShapes && Forma.Shapes
                ?_desk.Contacts.Select(c=>new {slot=Slots.Names[c.Slot],area=c.Area,crossings=c.Points}).ToArray():[],
            scan=trying?_desk.ScanStatus:"idle", poses=trying?_desk.Findings.Take(72).ToArray():[],
            corrections=trying?_desk.Corrections(look).Take(12).Select(c=>new {slot=Slots.Names[c.Slot],type=c.Type,label=Display(c.Label)}).ToArray():[],
            warnings=_desk.Inspect(look,AllowShapes && Forma.Shapes).Select(r=>new { code=r.Code,
                slot=r.Slot<0 ? null : Slots.Names[r.Slot], other=r.Other<0 ? null : Slots.Names[r.Other] }),
            items=look.Pieces.Select(p=>new {slot=Slots.Names[p.Slot], id=Index.ByKey[p.Key].Id,
                presence=trying?_desk.Room.Presence(p.Slot):null, channels=_desk.RulesFor(look,p).Channels,
                version=_desk.BaseFor(look,p) is { } item ? Display(item.Name) : null }),
            fitIsEstimate=true, visualCheck=trying && Fresh(look), review=ReviewState(look) });
    }

    private string Choices(JsonElement a)
    {
        Only(a,"session","revision","id","offset","board","choice");
        if (!Index.ById.TryGetValue(Read(a,"id",32),out var garment) || !Allowed(garment)) return Bad("unavailable_item");
        var room = _desk.Room;
        var key = garment.Key;
        var offset = Int(a,"offset",0,4096,0);
        Ensemble? look = null;
        if (a.TryGetProperty("choice",out _) || a.TryGetProperty("board",out _))
        {
            if (!CurrentBoard || Int(a,"board",1,int.MaxValue) != _desk.BoardId) return Bad("stale_board");
            look = _desk.Board.ElementAtOrDefault(Int(a,"choice",1,OutfitDesk.MaxSuggestions)-1);
            if (look == null || !look.Pieces.Any(p=>p.Key==key)) return Bad("invalid_choice");
            if (Index.Validate(look.Pieces,Prefs,_desk.Locks) is { } why) return Bad(why);
        }
        var (items, fallback) = room.BaseItems(key);
        var selected = look == null ? 0ul : look.BaseItems.GetValueOrDefault(look.Pieces.First(p=>p.Key==key).Slot);
        var groups = room.Options(key);
        var overrides = look?.Options.GetValueOrDefault(key.Mod);
        var versions = items.Select((item,i) =>
        {
            var rules = room.Rules(item.Id);
            return new { number = i+1, name = Display(item.Name), model = item.SetId, variant = (item.Model >> 16) & 255,
                automatic = i == fallback, selected = selected == 0 ? i == fallback : selected == item.Id,
                channels = rules.Channels, blocks = SlotNames(rules.Blocked), allowed = (rules.Blocked & _desk.Locks) == 0 };
        }).Take(256);
        return Json(new
        {
            ok = true, revision = _desk.Revision, id = garment.Id, versions,
            groupCount = groups.Length, offset,
            groups = groups.Select((g,i) => (g,i)).Skip(offset).Take(12).Select(entry =>
            {
                var g = entry.g;
                var explicitValues = overrides?.GetValueOrDefault(g.Group);
                var on = explicitValues ?? g.On;
                return new { number = entry.i+1, label = Display(g.Group), multi = g.Multi,
                    automatic = explicitValues == null, count = g.Choices.Count,
                    choices = g.Choices.Take(256).Select((v,j)=>new { number = j+1, label = Display(v), selected = on.Contains(v) }) };
            })
        });
    }

    private string Palette(JsonElement a)
    {
        Only(a,"session","revision","query");
        var query = Read(a,"query",72,"");
        var catalog = _desk.Room.Dyes;
        return Json(new { ok = true, revision = _desk.Revision,
            dyes = catalog.Where(d=>d.Name.Contains(query,StringComparison.OrdinalIgnoreCase) || d.Hex.Equals(query,StringComparison.OrdinalIgnoreCase))
                .Select(d=>new { id=d.Id, name=d.Name, hex=d.Hex, metallic=d.Metallic }),
            themes = DyeDesigner.Themes.Select(t=>DyeDesigner.Match(catalog,t)).OfType<DyePlan>()
                .Select(p=>new {id=p.Theme.Id,title=p.Theme.Title,main=p.Main.Id,accent=p.Accent.Id,detail=p.Detail.Id}) });
    }

    private string Configure(JsonElement a)
    {
        Only(a,"session","revision","board","choice","changes","palette","title","reason","shape","shapeRevision","fit","angle","view","observation");
        if (!CurrentBoard || _desk.BoardId != Int(a,"board",1,int.MaxValue)) return Bad("stale_board");
        int idx = Int(a,"choice",1,OutfitDesk.MaxSuggestions)-1;
        if (_desk.Board.ElementAtOrDefault(idx) is not { } old) return Bad("invalid_choice");
        var trying = ReferenceEquals(old,_desk.Preview);
        if (trying && !AllowPreview) return Bad("preview_disabled");
        if (trying && !_desk.RemotePreview) return Bad("manual_preview_active");
        if (trying && (Environment.TickCount64 - _lastEdit < 900 || _desk.Room.Busy)) return Bad("busy");
        if (Index.Validate(old.Pieces, Prefs, _desk.Locks) is { } issue) return Bad(issue);
        var next = old with
        {
            Title = a.TryGetProperty("title",out _) ? Words.Plain(Read(a,"title",60),60) : old.Title,
            Reason = a.TryGetProperty("reason",out _) ? Words.Plain(Read(a,"reason",280),280) : old.Reason,
            BaseItems = new(old.BaseItems), Dyes = new(old.Dyes)
        };
        if(Dressing(a,ref next) is { } failure)return Bad(failure);
        string? note=null;
        if(a.TryGetProperty("view",out _) || a.TryGetProperty("observation",out _))
        {
            if(!trying || !Fresh(old) || Read(a,"view",32)!=_viewed!.Token)return Bad("fresh_view_required");
            note=Words.Plain(Read(a,"observation",200),200);
        }
        var slots = old.Pieces.ToDictionary(p=>p.Slot);
        var changed = new HashSet<int>();
        var optionKeys = new HashSet<(string,int)>();
        var priorityKeys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (a.TryGetProperty("changes",out _))
        foreach (var row in ArrayOf(a,"changes",10))
        {
            Only(row,"slot","id","remove","version","options","dyes","priority");
            var slot = Slots.Of(Read(row,"slot",16));
            if (slot < 0 || !changed.Add(slot)) return Bad("invalid_slot");
            if (Flag(row,"remove"))
            {
                Only(row,"slot","remove");
                if (!slots.Remove(slot)) return Bad("invalid_slot");
                next.BaseItems.Remove(slot);
                next.Dyes.Remove(slot);
                continue;
            }
            if (row.TryGetProperty("id",out _))
            {
                if (!Index.ById.TryGetValue(Read(row,"id",32),out var replace) || !Allowed(replace)) return Bad("unavailable_item");
                if (!replace.Fits(slot)) return Bad("invalid_slot");
                if (!slots.TryGetValue(slot,out var prior) || prior.Key != replace.Key)
                {
                    slots[slot] = new(replace.Key,slot);
                    next.BaseItems.Remove(slot);
                    next.Dyes.Remove(slot);
                }
            }
            if (!slots.TryGetValue(slot,out var piece)) return Bad("invalid_slot");
            if(row.TryGetProperty("priority",out _))
            {
                if(!AllowPriority)return Bad("priority_disabled");
                string mod=piece.Key.Mod;
                if(!MaySuggestPriority(old,mod))return Bad("priority_protected");
                string mode=Read(row,"priority",12);
                if(mode is not ("auto" or "front" or "back" or "default") || !priorityKeys.Add(mod))
                    return Bad("invalid_priority");
                next=next.WithPriority(mod,mode=="default"?null:new PriorityRule(mode));
            }
            if (row.TryGetProperty("version",out _))
            {
                var version = Int(row,"version",0,256);
                if (version == 0) next.BaseItems.Remove(slot);
                else if (_desk.Room.BaseItems(piece.Key).Items.ElementAtOrDefault(version-1) is { Id: > 0 } item)
                    next.BaseItems[slot] = item.Id;
                else return Bad("invalid_base");
            }
            if (row.TryGetProperty("dyes",out var stains))
            {
                Only(stains,"first","second");
                var dye = new DyePair((byte)Int(stains,"first",0,255),(byte)Int(stains,"second",0,255,0));
                if (dye == default) next.Dyes.Remove(slot);
                else next.Dyes[slot] = dye;
            }
            if (!row.TryGetProperty("options",out _)) continue;
            var groups = _desk.Room.Options(piece.Key);
            foreach (var option in ArrayOf(row,"options",32))
            {
                Only(option,"group","values","automatic");
                int group = Int(option,"group",1,4096);
                if (groups.ElementAtOrDefault(group-1) is not { } definition ||
                    !optionKeys.Add((piece.Key.Mod,group))) return Bad("invalid_option");
                string[]? values = null;
                if (Flag(option,"automatic")) Only(option,"group","automatic");
                else
                {
                    if (!option.TryGetProperty("values",out var ids) || ids.GetArrayLength()>256) return Bad("invalid_option");
                    values = ids.EnumerateArray().Select(v=>v.TryGetInt32(out var n) && n is >= 1 and <= 256 && n<=definition.Choices.Count
                        ? definition.Choices[n-1] : throw new InvalidDataException()).ToArray();
                }
                next = next.WithOption(piece.Key.Mod,definition.Group,values);
            }
        }
        next = next with { Pieces = slots.Values.OrderBy(p=>p.Slot).ToArray(),
            Priorities=next.Priorities.Where(o=>slots.Values.Any(p=>p.Key.Mod==o.Key)).ToDictionary(StringComparer.OrdinalIgnoreCase),
            Options = next.Options.Where(o=>slots.Values.Any(p=>p.Key.Mod==o.Key)).ToDictionary() };
        if(priorityKeys.Count!=0)
        {
            var order=_desk.Room.Priorities(PriorityInput.From(_desk,next));
            if(order==null)return Bad("invalid_priority");
            if(order.Blocked)return Bad("priority_protected");
        }
        if (a.TryGetProperty("palette",out _))
        {
            var palette = Read(a,"palette",24);
            if (palette=="none") next.Dyes.Clear();
            else
            {
                var theme = DyeDesigner.Themes.FirstOrDefault(t=>t.Id==palette);
                if (theme == null || DyeDesigner.Match(_desk.Room.Dyes,theme) is not { } plan) return Bad("invalid_dye");
                next = next with { Dyes = plan.For(_desk,next) };
                if (next.Dyes.Count == 0) return Bad("no_dye_channels");
            }
        }
        if(trying)
        {
            if(LiveEdits>=ReviewLimit)return Bad("review_limit");
            if(ReferenceEquals(_awaitingReview,old) && !Fresh(old))return Bad("fresh_view_required");
        }
        if (_desk.Refine(idx,next) is { } error) return Bad(error);
        if (trying)
        {
            ++LiveEdits;
            _lastEdit=Environment.TickCount64;
            _viewed=null;
            if(note!=null)
            {
                _observations.Add(note);
                _awaitingReview=next;
            }
        }
        return Ack(trying ? "preview_requested" : "choice_updated");
    }
}
