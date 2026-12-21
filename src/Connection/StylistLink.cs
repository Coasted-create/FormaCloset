using System.Text.Json;
using FormaCloset.Styling;

namespace FormaCloset.Connection;

/// <summary>One opt-in lease, ending on close, logout, unload or an explicit disconnect. Only runs on the framework thread.</summary>
internal sealed partial class StylistLink(OutfitDesk desk) : IDisposable
{
    private readonly OutfitDesk _desk = desk;
    private PreviewPipe? _pipe;
    private string _session = "";
    private long _last, _opened;
    private int _photoLease;
    private int _ownBoard;
    private bool CurrentBoard => _ownBoard != 0 && _desk.BoardId == _ownBoard && _desk.Source == Origin.Assistant;
    private long _lastEdit;
    internal bool Listening => _pipe != null && !_pipe.Failed;
    internal bool Connected => Listening && _last > 0 && Environment.TickCount64 - _last < 600_000;
    internal bool AllowPhotos { get; private set; }
    internal bool AllowPreview { get; private set; }
    internal string? Error { get; private set; }
    internal string LastTool { get; private set; } = "";
    internal int Calls { get; private set; }

    internal bool Start(string pipeName = "FormaCloset.Stylist.v1")
    {
        if (Listening) return true;
        Stop();
        _pipe = new PreviewPipe(pipeName);
        if (!Listening)
        {
            Stop();
            Error = "pipe_failed";
            return false;
        }
        _session = Guid.NewGuid().ToString("N");
        _opened = Environment.TickCount64;
        Error = null;
        return true;
    }

    internal void Permissions(bool photos, bool preview)
    {
        if (!Listening || photos == AllowPhotos && preview == AllowPreview) return;
        Interlocked.Increment(ref _photoLease);
        CancelRelay("permissions_changed");
        AllowPhotos = photos;
        AllowPreview = preview;
        if(!preview)ClearEvidence();
        if (!preview && _desk.RemotePreview) _desk.Revert(true);
        _desk.Changed();
    }

    internal void Update()
    {
        StudioTick();
        if (_pipe == null)
        {
            if (_relay?.Local!=null) UpdateRelay();
            return;
        }
        if (_pipe.Failed || Environment.TickCount64 - Math.Max(_last, _opened) > 30 * 60 * 1000)
        {
            var reason = _pipe.Failed ? "pipe_failed" : "expired";
            Stop();
            Error = reason;
            return;
        }
        if (_relay?.Disconnected?.IsCompleted == true) CancelRelay("disconnected");
        UpdateRelay();
        _pipe.Pump((line, closed) =>
        {
            var task = Handle(line);
            if (_relay is { } r && ReferenceEquals(task,r.Reply.Task)) r.Disconnected=closed;
            return task;
        });
    }

    internal void Stop()
    {
        var old = _pipe;
        _pipe = null;
        _session = LastTool = "";
        _ownBoard = 0;
        ResetReviews();
        _last = _lastEdit = _opened = Calls = 0;
        AllowPriority = AllowPhotos = AllowPreview = AllowShapes = AllowDesign = AllowViews = false;
        CancelRelay("disabled");
        ClearStudioViews();
        Interlocked.Increment(ref _photoLease);
        try { old?.Dispose(); }
        finally { if (_desk.RemotePreview) _desk.Revert(true); }
    }

    public void Dispose() => Stop();

    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false, MaxDepth = 9 };
    private static string Json(object result) => JsonSerializer.Serialize(result);
    private static string Bad(string code) => Json(new { ok = false, error = code });
    private static string Read(JsonElement obj, string key, int limit, string? fallback = null)
    {
        if (obj.TryGetProperty(key, out var item))
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { } s && s.Length <= limit &&
                !s.Any(char.IsControl) && (!string.IsNullOrWhiteSpace(s) || fallback != null))
                return s.Trim();
            throw new InvalidDataException();
        }
        return fallback ?? throw new InvalidDataException();
    }

    private static int Int(JsonElement obj, string key, int min, int max, int fallback = -1)
    {
        if (obj.TryGetProperty(key, out var item))
        {
            if (item.TryGetInt32(out var n) && n >= min && n <= max) return n;
            throw new InvalidDataException();
        }
        return fallback != -1 ? fallback : throw new InvalidDataException();
    }

    private static bool Flag(JsonElement obj, string key) => obj.TryGetProperty(key, out var b) && b.GetBoolean();
    private static JsonElement.ArrayEnumerator ArrayOf(JsonElement obj, string key, int max)
    {
        if (!obj.TryGetProperty(key, out var value) || value.GetArrayLength() < 1 || value.GetArrayLength() > max)
            throw new InvalidDataException();
        return value.EnumerateArray();
    }
    private static void Only(JsonElement obj, params string[] allowed)
    {
        foreach (var prop in obj.EnumerateObject()) if (!allowed.Contains(prop.Name)) throw new InvalidDataException();
    }

    internal Task<string> Handle(string line)
    {
        static Task<string> Result(string value) => Task.FromResult(value);
        try
        {
            if (!Listening) return Result(Bad("disabled"));
            using var doc = JsonDocument.Parse(line, Options);
            var req = doc.RootElement;
            Only(req, "tool", "arguments");
            var tool = Read(req, "tool", 32);
            if (!req.TryGetProperty("arguments", out var args) || args.ValueKind != JsonValueKind.Object)
                return Result(Bad("bad_arguments"));
            if (tool == "closet_status")
            {
                Only(args);
                Record(tool);
                return Result(Status());
            }
            if (Read(args, "session", 32) != _session) return Result(Bad("stale_session"));
            if (!args.TryGetProperty("revision", out var rev) || !rev.TryGetInt64(out var value) || value != _desk.Revision)
                return Result(Bad("stale_revision"));
            if (tool == "closet_revert")
            {
                Only(args, "session", "revision");
                if (!AllowPreview) return Result(Bad("preview_disabled"));
                Record(tool);
                return Result(_desk.Revert(true) is { } issue ? Bad(issue) : Ack("revert_requested"));
            }
            if (!_desk.Room.Ready) return Result(Bad("wardrobe_not_ready"));
            Record(tool);
            switch (tool)
            {
                case "closet_shapes": return Result(Shapes(args));
                case "closet_recall": return Result(Recall(args));
                case "closet_view": return StartRelay(args,true);
                case "closet_designer": return StartRelay(args,false);
                case "closet_inspect": return Result(Inspect(args));
                case "closet_options": return Result(Choices(args));
                case "closet_palette": return Result(Palette(args));
                case "closet_configure": return Result(Configure(args));
                case "closet_search": return Result(Search(args));
                case "closet_photos": return Photos(args);
                case "closet_ideas": return Result(Ideas(args));
                case "closet_saved": return Result(Saved(args));
                case "closet_propose": return Result(Propose(args));
                case "closet_preview": return Result(Preview(args));
                default: return Result(Bad("unknown_tool"));
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or InvalidDataException or FormatException or ArgumentException)
        { return Result(Bad("bad_arguments")); }
    }

    private void Record(string tool)
    {
        _last = Environment.TickCount64;
        LastTool = tool;
        ++Calls;
    }

    private string Ack(string state) => Json(new { ok = true, state, revision = _desk.Revision, board = _desk.BoardId });
    private ClothingIndex Index => _desk.Index;
    private StylePreferences Prefs => _desk.Preferences;
    private bool Allowed(Garment garment, bool worn = false) =>
        ClothingIndex.Eligible(garment, Prefs, worn ? 0 : _desk.Locks, Words.Banned(Prefs.Avoid));
    private static IEnumerable<string> SlotNames(int mask) => Slots.All(mask).Select(i => Slots.Names[i]);
    private object Describe(Garment g) => new
    {
        id = g.Id, name = g.Name, maker = g.Author, shelf = g.Shelf, kind = g.Kind,
        slots = SlotNames(g.SlotsMask), packageSlots = SlotNames(g.PackageMask), favorite = g.Favorite(Prefs),
        tags = g.Tags, inferred = g.Suggestions, visualTags=AllowPhotos?g.Vision.Tags:[],
        preference = StyleMemory.Affinity(g,Prefs) switch { < 0 => "less", > 0 => "more", _ => "neutral" },
        notes = g.Label(Prefs), bodyTag = g.Fit.ToString().ToLowerInvariant(),
        set = Index.IsSet(g), variations = g.VersionCount, photo = AllowPhotos && _desk.Room.Photo(g.Key) != null,
        previewColors = AllowPhotos ? g.Colors.Select(c=>new {name=c.Name,hex=c.Hex,percent=c.Percent}).ToArray() : []
    };

    private object DescribePick(Pick pick)
    {
        var item = Index.ByKey[pick.Key];
        return new { id = item.Id, name = item.Name, slot = Slots.Names[pick.Slot] };
    }

    private object Look(Ensemble look) => new
    {
        title = look.Title, reason = look.Reason, items = look.Pieces.Select(DescribePick),
        angle=look.Angle, fit=CanFit && look.Fit!=default?look.Fit.Controls:null,
        shape = AllowShapes && Forma.Shapes && look.Shape is { } s
            ? new { id=s.Id.ToString("N"),revision=s.Revision,name=s.Name } : null,
        configuredGroups = look.Options.Values.Sum(o=>o?.Count ?? 0),
        customBases = look.BaseItems.Keys.Where(s=>Slots.Bit(s)!=0).Select(s=>Slots.Names[s]),
        dyes = look.Dyes.Where(k=>Slots.Bit(k.Key)!=0).Select(k=>new { slot=Slots.Names[k.Key], first=k.Value.First, second=k.Value.Second })
    };

    private string Status()
    {
        var ready = _desk.Room.Ready;
        var banned = Words.Banned(Prefs.Avoid);
        var eligible = ready ? Index.All.Where(g => ClothingIndex.Eligible(g, Prefs, _desk.Locks, banned)).ToArray() : [];
        var draftOk = ready && (_desk.Draft.Count == 0 || Index.Validate(_desk.Draft, Prefs, _desk.Locks) == null);
        var canPreview = ready && AllowPreview && _desk.Room.Problem == "" && !_desk.Room.Busy &&
            (!_desk.HasPreview || _desk.RemotePreview);
        // Keep the original A/B/C numbers when a newly locked or excluded outfit
        // has to disappear. A fresh chat session cannot claim an older board.
        var proposals = ready && CurrentBoard ? _desk.Board.Select((look,i)=>(look,i))
            .Where(x=>Index.Validate(x.look.Pieces,Prefs,_desk.Locks)==null && _desk.Draft.All(x.look.Pieces.Contains))
            .Select(x=>new { choice=x.i+1, selected=x.i==_desk.Selected, trying=ReferenceEquals(_desk.Preview,x.look),
                outfit=Look(x.look) }).ToArray() : [];
        return Json(new
        {
            ok = true, session = _session, revision = _desk.Revision, ready,
            review=ReviewState(_desk.Preview),
            access = new { priorities=AllowPriority, outfitFit=CanFit, photos = AllowPhotos, preview = AllowPreview, canPreview, canRevert = _desk.RemotePreview,
                shapes=AllowShapes && Forma.Shapes, characterViews=AllowViews && Forma.Views,
                angles=AllowViews && Forma.Views && Forma.Angles, designer=AllowDesign && Forma.Edits,
                faceViews=AllowViews && Forma.Face, faceAngles=AllowViews && Forma.FaceAngles, features=AllowViews && Forma.Features },
            readingColors = AllowPhotos && _desk.ReadingColors,
            previewColors = AllowPhotos ? eligible.SelectMany(g=>g.Colors).GroupBy(c=>c.Name)
                .Select(g=>new {name=g.Key, count=g.Count()}).OrderByDescending(g=>g.count).ToArray() : [],
            busy = _desk.Room.Busy, preview = _desk.RemotePreview ? "assistant" : _desk.HasPreview ? "manual" : "none",
            occasion=_desk.Intent.Occasion, aesthetic=_desk.Intent.Aesthetic,
            requestedSlot=_desk.Intent.Slot<0?"":Slots.Names[_desk.Intent.Slot],
            failed = _desk.Room.Failed, eligible = eligible.Length, brief = Prefs.Brief, avoid = Prefs.Avoid,
            locked = SlotNames(_desk.Locks), draftOk, draft = draftOk ? _desk.Draft.Select(DescribePick).ToArray() : [],
            wearing = ready ? _desk.Worn.Where(w => w.Key != null && Index.ByKey.TryGetValue(w.Key.Value, out var g) && Allowed(g,true))
                .Select(w => new { slot = Slots.Names[w.Slot], item = Index.ByKey[w.Key!.Value].Name, trying = w.Tried,
                    id = Index.ByKey[w.Key!.Value].Id, locked = _desk.IsLocked(w.Slot),
                    photo = AllowPhotos && _desk.Room.Photo(w.Key!.Value) != null }).ToArray() : [],
            shelves = eligible.GroupBy(g => g.Shelf).Take(100).Select(g => new { id = g.Key, name = g.First().ShelfName, count = g.Count() }),
            maxSuggestions=OutfitDesk.MaxSuggestions, board = CurrentBoard ? _desk.BoardId : 0, choices = CurrentBoard ? _desk.Board.Length : 0, proposals
        });
    }

    private string Search(JsonElement a)
    {
        Only(a, "session","revision","query","shelf","slot","favorite","sets","sameSet","newest","offset","limit","color","similar");
        var color = Read(a,"color",16,"");
        var similar=Read(a,"similar",32,"");
        if ((similar!="" || color!="") && !AllowPhotos) return Bad("photos_disabled");
        if (similar!="" && (!Index.ById.TryGetValue(similar,out var source) || !Allowed(source)))return Bad("unavailable_item");
        if (color!="" && !PreviewPalette.Families.Contains(color)) return Bad("invalid_color");
        var name = Read(a,"slot",16,"");
        var slot = Slots.Of(name);
        if (name != "" && slot == -1) return Bad("invalid_slot");
        var offset = Int(a,"offset",0,1000000,0);
        var limit = Int(a,"limit",1,40,16);
        var set = Read(a,"sameSet",32,"");
        if (set != "" && (!Index.ById.TryGetValue(set, out var key) || !Allowed(key))) return Bad("unavailable_item");
        var page = Index.Search(new(Read(a,"query",120,""),Read(a,"shelf",56,""),slot,Flag(a,"favorite"),
            Flag(a,"sets"),false,Flag(a,"newest"),set,color,similar,AllowPhotos), Prefs,_desk.Locks,true,offset,limit);
        return Json(new { ok = true, revision = _desk.Revision, total = page.Total, offset, items = page.Results.Select(Describe) });
    }

    private Task<string> Photos(JsonElement a)
    {
        Only(a,"session","revision","ids");
        if (!AllowPhotos) return Task.FromResult(Bad("photos_disabled"));
        var photos = new Dictionary<string,GarmentPhoto>();
        foreach (var id in ArrayOf(a,"ids",6))
        {
            if (id.GetString() is not { Length: > 0 and <= 32 } name || !Index.ById.TryGetValue(name,out var g) ||
                !Allowed(g, _desk.Worn.Any(w => w.Key == g.Key)) ||
                _desk.Room.Photo(g.Key) is not { } photo || !photos.TryAdd(name,photo))
                return Task.FromResult(Bad("photo_unavailable"));
        }
        int lease = Volatile.Read(ref _photoLease);
        long revision = _desk.Revision;
        return Task.Run(() =>
        {
            var result = new List<object>();
            int bytes = 0;
            foreach (var (id, file) in photos)
            {
                if (lease != Volatile.Read(ref _photoLease)) return Bad("photos_disabled");
                if (file.Read() is not { } shot) return Bad("photo_unavailable");
                if ((bytes += shot.Bytes.Length) > 1024 * 1024) return Bad("fewer_photos");
                result.Add(new { id, mimeType = shot.Type, data = Convert.ToBase64String(shot.Bytes) });
            }
            return lease != Volatile.Read(ref _photoLease) ? Bad("photos_disabled") :
                Json(new { ok = true, revision, photos = result });
        });
    }

    private string Ideas(JsonElement a)
    {
        Only(a,"session","revision","query","seed","occasion","aesthetic","slot","anchor","count");
        var selected=_desk.Intent;
        var slot=Read(a,"slot",16,selected.Slot<0?"":Slots.Names[selected.Slot]);
        var intent=new StylistIntent(Read(a,"occasion",20,selected.Occasion),Read(a,"aesthetic",20,selected.Aesthetic),Slots.Of(slot));
        if(!intent.Valid || slot!="" && intent.Slot<0)return Bad("invalid_intent");
        var id=Read(a,"anchor",32,"");
        Garment? anchor=null;
        if(id!="" && (!Index.ById.TryGetValue(id,out anchor) || !Allowed(anchor)))return Bad("unavailable_item");
        var suggestions = _desk.Ideas(Read(a,"query",120,""),Int(a,"seed",0,999999,0),AllowPhotos,intent,anchor,Int(a,"count",1,OutfitDesk.MaxSuggestions,3));
        return Json(new { ok = true, revision = _desk.Revision, outfits = suggestions.Select(Look) });
    }

    private string Saved(JsonElement a)
    {
        Only(a,"session","revision","offset");
        var offset = Int(a,"offset",0,250,0);
        var saved = EligibleSaved();
        return Json(new { ok = true, revision = _desk.Revision, total = saved.Length, offset,
            outfits = saved.Skip(offset).Take(10).Select(Look) });
    }

    private string Propose(JsonElement a)
    {
        Only(a,"session","revision","outfits");
        var looks = new List<Ensemble>();
        foreach (var look in ArrayOf(a,"outfits",OutfitDesk.MaxSuggestions))
        {
            Only(look,"title","reason","items","shape","shapeRevision","fit","angle");
            var picks = new List<Pick>();
            foreach (var row in ArrayOf(look,"items",10))
            {
                Only(row,"id","slot");
                if (!Index.ById.TryGetValue(Read(row,"id",32),out var g) || !Allowed(g)) return Bad("unavailable_item");
                var slot = Slots.Of(Read(row,"slot",16));
                if (!g.Fits(slot)) return Bad("invalid_slot");
                picks.Add(new(g.Key,slot));
            }
            var candidate=new Ensemble(Words.Plain(Read(look,"title",60),60),Words.Plain(Read(look,"reason",280),280),
                picks.OrderBy(p=>p.Slot).ToArray());
            if(Dressing(look,ref candidate) is { } why)return Bad(why);
            looks.Add(candidate);
        }
        if (_desk.Present(looks.ToArray(),Origin.Assistant) is { } error) return Bad(error);
        _ownBoard = _desk.BoardId;
        return Ack("choices_shown");
    }

    private string Preview(JsonElement a)
    {
        Only(a,"session","revision","board","choice");
        if (!AllowPreview) return Bad("preview_disabled");
        if (!CurrentBoard || _desk.BoardId != Int(a,"board",1,int.MaxValue)) return Bad("stale_board");
        int idx = Int(a,"choice",1,OutfitDesk.MaxSuggestions)-1;
        if (idx >= _desk.Board.Length) return Bad("invalid_choice");
        if (_desk.Board[idx].Fit!=default && !CanFit)return Bad("fit_disabled");
        if(!AllowPriority && _desk.Board[idx].Priorities.Count>0)return Bad("priority_disabled");
        if (_desk.Board[idx].Shape != null && (!AllowShapes || !Forma.Shapes)) return Bad("shapes_disabled");
        if (Environment.TickCount64 - _lastEdit < 900) return Bad("busy");
        if (_desk.Try(_desk.Board[idx],true) is { } problem) return Bad(problem);
        _lastEdit = Environment.TickCount64;
        _desk.Select(idx);
        return Ack("preview_requested");
    }
}
