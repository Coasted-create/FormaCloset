using FormaCloset.Closet;
using FormaCloset.Connection;
using FormaCloset.Core;
using FormaCloset.Game;
using FormaCloset.Styling;
using FormaCloset.Wear;

namespace FormaCloset.Studio;

/// <summary>Framework thread only. Background indexing sees immutable rows, never services or IPC objects.</summary>
internal sealed class LiveRoom : IOutfitRoom
{
    private readonly Plugin _plugin;
    private readonly GameState _game;
    private readonly Action<Exception> _onError;
    private Wardrobe Wardrobe => _plugin.Wardrobe;
    private ClosetSession Session => _plugin.Session;
    private readonly Func<int,string?> _gameItem;
    private readonly string _looksPath;
    private Task<PreviousLook[]>? _previous;
    private Task<ClothingIndex>? _building;
    private readonly PreviewSampler _sampler = new();
    private int _epoch, _serial;
    private long _nextIndex;
    private string _actor = "";
    private Ensemble? _active;
    private Dalamud.Plugin.Ipc.ICallGateSubscriber<string,string>? _bridge;
    public FormaBridge Forma { get; }
    private string Exchange(string input)
    {
        _bridge ??= _plugin.PluginInterface.GetIpcSubscriber<string,string>("Forma.Closet.v1");
        if (!_bridge.HasFunction) { _bridge=null; return "{}"; }
        try { return _bridge.InvokeFunc(input); }
        catch { _bridge=null; return "{}"; }
    }
    private (Guid Step, Ensemble Look, string Owner, int Verified)? _keep;
    private (string Owner,Ensemble Look,long Due,long Until,bool Live)? _fitWatch;
    public bool WearingFit=>_fitWatch!=null;
    public void ReleaseFit()
    {
        Desk.ContinueFit=false;
        if(_fitWatch is not { } watch)return;
        _fitWatch=null;
        if(watch.Live)Forma.End();
    }

    private void CheckWornFit()
    {
        if(_fitWatch is not { } watch)return;
        if(_game.PlayerKey()!=watch.Owner || _problem!="" || Busy || Trying || !Ready)
        { ReleaseFit();return; }
        long now=Environment.TickCount64;
        if(now<watch.Due)return;
        var showing=Session.ShowingNow(_=>null);
        bool worn=watch.Look.Pieces.All(p=>showing.Any(x=>x.Slot==p.Slot && !x.Trying && x.Key==p.Key) &&
            (!watch.Look.BaseItems.TryGetValue(p.Slot,out var item) || Wardrobe.VersionShowing(p.Key) is >=0 and var v &&
                BaseItems(p.Key).Items.ElementAtOrDefault(v)?.Id==item));
        if(!worn)
        {
            if(watch.Live || now>=watch.Until)ReleaseFit();
            else _fitWatch=watch with {Due=now+500};
            return;
        }
        if(watch.Live?!Forma.Refresh():Forma.Begin(watch.Look.Shape,watch.Look.Fit)!=null)
        {ReleaseFit();return;}
        _fitWatch=watch with {Due=now+500,Live=true};
    }
    internal void FinishKeep()
    {
        if (_keep is not { } tx) return;
        if (Wardrobe.Step(tx.Step) == StepState.Pending)
        {
            if (tx.Look.RequiresForma) Forma.Refresh();
            return;
        }
        Forma.End();
        _keep = null;
        if (Wardrobe.Step(tx.Step) == StepState.Done && !Failed && tx.Owner == _game.PlayerKey())
        {
            Desk.Remember(tx.Look,0,true);
            Desk.RememberSetup(tx.Look,verified:tx.Verified);
            if(Desk.ContinueFit && tx.Look.Fit!=default)
            {
                long now=Environment.TickCount64;
                _fitWatch=(tx.Owner,tx.Look,now+1200,now+7500,false);
            }
        }
        Desk.ContinueFit=false;
    }
    private (int Library,int Sort,int Language,string Body) _published, _pending;
    private (int Showing,int Wardrobe) _showing = (-1,-1);
    private string _problem = "";
    private bool _ready;
    internal OutfitDesk Desk { get; }

    internal LiveRoom(Plugin plugin, GameState game, Func<int,string?> gameItem, string pluginConfigs, Action<Exception> onError)
    {
        _plugin = plugin;
        _game = game;
        _gameItem = gameItem;
        _onError = onError;
        Forma = new(Exchange);
        Wardrobe.Forma=Forma;
        _looksPath = Path.Combine(pluginConfigs, "ModCloset2", "looks.json");
        Desk = new OutfitDesk(plugin.Config.Studio, this)
        {
            History = new(Path.Combine(pluginConfigs, "FormaCloset", "suggestion-history.json")),
            Photos = new(Path.Combine(pluginConfigs, "FormaCloset", "lookbook"))
        };
        Wardrobe.CurrentIndex=()=>_ready && _published.Library==_plugin.Library.Version?Desk.Index:null;
        Wardrobe.LockedSlots=()=>Desk.Locks;
    }

    public IReadOnlyList<GameDye> Dyes => _plugin.GearIndex.Dyes;
    public ItemRules Rules(ulong id) => _plugin.GearIndex.Rules(id);
    private long _nextContext;
    public DressContext Context { get; private set; }
    public string Body => _plugin.MyBody();
    public string? Observed(int slot)=>_active!=null && !Busy && Slots.Bit(slot)!=0 ?
        Wardrobe.VisibleMod(GearSlots.Worn[slot].Name):null;
    public PriorityPlan? Priorities(PriorityInput input)=>ReferenceEquals(_active,input.Outfit) && Wardrobe.PreviewOrder!=null?
        Wardrobe.PreviewOrder:Wardrobe.Plan(input);
    public PriorityBatch? ReviewRange()=>!Ready || Busy || Trying || GameIssue()!="" || _keep!=null ||
        _actor!=_game.PlayerKey()?null:Wardrobe.ReviewPriorities(Desk.Index,Desk.Preferences.Priorities,Desk.Locks);
    public bool Normalize(PriorityBatch batch)=>Ready && !Busy && !Trying && _keep==null && GameIssue()=="" &&
        _actor==batch.Owner && ReferenceEquals(batch.Index,Desk.Index) && batch.Locks==Desk.Locks &&
        Wardrobe.Normalize(batch,Desk.Preferences.Priorities);
    public string? Mismatch(int slot) => _active != null && !Busy && Wardrobe.Previewing && Slots.Bit(slot)!=0
        ? Wardrobe.StudioMismatch(GearSlots.Worn[slot].Name) : null;
    public string Presence(int slot)=>_active!=null && !Busy && Slots.Bit(slot)!=0 ?
        Wardrobe.StudioPresence(GearSlots.Worn[slot].Name) : "pending";
    public Task<PoseFinding[]>? Scan(Ensemble outfit,CancellationToken token) =>
        _active==outfit && !Busy && Ready && Session.StudioMatches(outfit) && GameIssue()=="" ?
            Session.ScanPoses(outfit,token) : null;
    public bool Ready => _ready;
    public string Problem => _problem;
    public bool Busy => Wardrobe.Busy || Wardrobe.Restoring;
    public bool Trying => Wardrobe.Previewing || Session.Trying.Active;
    public bool CanUndo => Ready && _problem == "" && _plugin.Journal.NextUndo is { EquipmentOnly: true } entry &&
        entry.Owner == _actor && (entry.PriorityOnly || Session.CanUndoStudio(entry.Id));
    public string Status => Session.Status?.Text ?? "";
    public bool Failed => Wardrobe.Message.IsError && Wardrobe.Message.Serial > _serial;
    public void Language(string code) => Session.Language = code;
    public void Save() => _plugin.SaveConfig();
    public void Undo()
    {
        if (Busy || Trying || !CanUndo || GameIssue() != "") return;
        if (_plugin.Journal.NextUndo is not { EquipmentOnly:true } entry || !Wardrobe.CheckStudioUndo(entry)) return;
        if(entry.PriorityOnly)Wardrobe.Undo(entry.Id);
        else
        {
            ReleaseFit();
            Session.Undo();
        }
    }
    public void Rescan()
    {
        if (Trying || Busy) return;
        _ready = false;
        _published = default;
        _previous = null;
        Session.Rescan();
    }

    internal IReadOnlyList<PreviousLook> Previous()
    {
        if (_previous == null)
        {
            var path = _looksPath;
            _previous = Task.Run(() => PreviousLook.Read(path));
        }
        if (_previous.IsFaulted) _ = _previous.Exception;
        return _previous.IsCompletedSuccessfully ? _previous.Result : [];
    }

    public GarmentPhoto? Photo(PartKey key) => _plugin.Library.Part(key) is { } p ? Session.GeneratedPhoto(p) : null;

    public OptionChip[] Options(PartKey key) => Desk.Index.ByKey.ContainsKey(key) ? Session.StudioOptions(key) : [];
    public (IReadOnlyList<Library.ItemChoice> Items, int Default) BaseItems(PartKey key) =>
        Desk.Index.ByKey.ContainsKey(key) && _plugin.Library.Part(key) is { } part
            ? (part.Versions,Session.DefaultVersion(part)) : (Array.Empty<Library.ItemChoice>(),0);
    public bool OpenMod(PartKey key) => Desk.Index.ByKey.ContainsKey(key) && _plugin.Library.Part(key) is { } part &&
        _plugin.Ipc.OpenMod(key.Mod, part.Mod.Name) == Ipc.PenumbraSuccess;

    internal bool CheckActor()
    {
        var current = _game.LoggedIn ? _game.PlayerKey() : "";
        if (_actor == current) return current != "";
        var hadActor = _actor.Length != 0;
        _actor = current;
        _ready = false;
        _published = _pending = default;
        _showing = (-1,-1);
        _nextIndex = 0;
        ReleaseFit();
        Desk.ResetActor();
        Context=default;
        _nextContext=0;
        Forma.End();
        _active = null;
        return !hadActor && current.Length > 0;
    }

    private string GameIssue()
    {
        var why = _game.WhyNot();
        if (why != "") return why;
        if (!_plugin.Ipc.PenumbraAvailable || !_plugin.Ipc.GlamourerAvailable)
            return StudioView.T("Enable Penumbra and Glamourer to try on outfits.","Aktiviere Penumbra und Glamourer zum Anprobieren.");
        if (_game.InCombatOrDuty) return StudioView.T("Try-ons pause in combat and duties.","Anprobieren pausiert im Kampf und in Inhalten.");
        if (_game.Zoning || Wardrobe.Restoring) return StudioView.T("Waiting for your character…","Warte auf deine Figur…");
        return "";
    }

    internal void Update()
    {
        var library = _plugin.Library;
        var progress = library.Progress;
        var target = (library.Version, Session.SortStamp, Loc.Version, _plugin.MyBody());
        if (_building is { IsCompleted:true } done)
        {
            _building = null;
            if (done.IsFaulted) _onError(done.Exception!);
            else if (_pending == target && done.IsCompletedSuccessfully)
            {
                Desk.Replace(done.Result);
                _published = _pending;
            }
        }
        if (_published != target && _building == null && Environment.TickCount64 >= _nextIndex && _actor != "" &&
            (progress.Ready || progress.Read > 0))
        {
            _nextIndex = Environment.TickCount64 + (progress.Ready ? 300 : 1800);
            _pending = target;
            var rows = Session.StudioClothing();
            var mods = library.ReviewSnapshot();
            var epoch = ++_epoch;
            string body = target.Item4;
            _building = Task.Run(() => ClothingIndex.Build(rows, body, epoch, mods));
        }
        _ready = _actor != "" && progress.Ready && _published == target && progress.Problem.Length == 0;
        _problem = progress.Problem != "" ? progress.Problem : GameIssue();
        if (_problem.Length == 0 && !_ready)
            _problem = StudioView.T("Reading wardrobe","Garderobe wird gelesen") + $"  ·  {progress.Read:N0} / {progress.Mods:N0}";
        var showing = (Session.ShowingStamp, Wardrobe.Version);
        WornItem[]? worn = null;
        if (showing != _showing)
        {
            _showing = showing;
            worn = Session.ShowingNow(_gameItem).Select(w => new WornItem(w.Slot,w.Key,Words.Plain(w.Name,112),w.Trying)).ToArray();
        }
        if (_active?.RequiresForma==true && !Forma.Refresh())
        {
            Desk.Revert();
            Desk.Problem("lease_lost");
        }
        if (_active != null && !Busy && !Wardrobe.Previewing)
        {
            Forma.End();
            _active = null;
        }
        Desk.Sync(worn);
        Desk.PollScan();
        CheckWornFit();
        if(!_ready || _problem!="")Context=default;
        else if(Environment.TickCount64>=_nextContext)
        {
            Context=_game.DressContext();
            _nextContext=Environment.TickCount64+1000;
        }
        if (_ready && _problem == "" && !Busy && !_plugin.Config.Closet.PhotosOff)
            _sampler.Update(Desk, Photo);
    }

    public string? Try(Ensemble outfit, ClothingIndex snapshot, int locks)
    {
        if (_keep!=null || !Ready || Busy || GameIssue() != "" || _actor == "" || _actor != _game.PlayerKey() ||
            !ReferenceEquals(snapshot,Desk.Index) || _published.Library != _plugin.Library.Version) return "unavailable";
        if (Wardrobe.Previewing && (_active == null || !Session.StudioMatches(_active))) return "manual_preview_active";
        if (outfit.Pieces.Any(g => Wardrobe.OthersTemporary.ContainsKey(g.Key.Mod))) return "in_use";
        // Competing high-priority clothing previews must finish first. Lower-priority body settings stay untouched.
        if (Wardrobe.OthersTemporary.Any(kv => kv.Value.Priority >= _plugin.Config.TemporaryPriority &&
            _plugin.Library.PartsOf(kv.Key).Any(p => ClothingIndex.IsGear(p.Key.Socket)))) return "in_use";
        string actor = _actor;
        int library = _plugin.Library.Version;
        _serial = Wardrobe.Message.Serial;
        if (Desk.CheckSetup(outfit) is { } problem) return problem;
        var order=PriorityInput.From(Desk,outfit);
        if(Priorities(order) is {Blocked:true})return "priority_protected";
        ReleaseFit();
        var previous = _active;
        if (Forma.Begin(outfit.Shape,outfit.Fit) is { } why) return why;
        if (!Session.StudioTry(outfit, snapshot, locks, _active, requests =>
            Wardrobe.PreviewStudio(requests, () => _game.PlayerKey() == actor && library == _plugin.Library.Version &&
                (!outfit.RequiresForma || Forma.Refresh(true)) &&
                Session.StudioMatches(outfit) && Session.StudioValid(outfit,snapshot,locks),order)))
        {
            if (Forma.Begin(previous?.Shape,previous?.Fit??default)!=null) Restore();
            return "unavailable";
        }
        _active = outfit;
        if (Failed && !Wardrobe.Previewing) { Forma.End(); _active=null; return "preview_failed"; }
        return null;
    }

    public void Restore()
    {
        if (_keep!=null) return;
        Forma.End();
        if (_active == null && !Session.Trying.Active) return;
        Session.PutBack();
        _active = null;
    }

    public bool Keep()
    {
        if (_keep != null || _active == null || !Session.StudioMatches(_active) || !Ready || Busy || GameIssue() != "" ||
            _actor != _game.PlayerKey() || !Wardrobe.Previewing || Failed ||
            _published.Library != _plugin.Library.Version ||
            !Session.StudioValid(_active,Desk.Index,Desk.Locks) || Desk.CheckSetup(_active)!=null ||
            _active.Fit!=default && !Forma.Refresh(true) ||
            _active.Shape!=null && !Forma.CanCommit(_active.Shape)) return false;
        int verified=_active.Pieces.Where(p=>Presence(p.Slot)=="matched").Sum(p=>Slots.Bit(p.Slot));
        if (Session.KeepStudio(_active.Title) is not { } step) return false;
        _keep = (step, _active, _actor,verified);
        _active = null;
        return true;
    }
}
