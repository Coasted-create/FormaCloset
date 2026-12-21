using FormaCloset.Core;

namespace FormaCloset.Styling;

internal sealed record PoseFinding(int Slot,string Pose,string Issue,string Area,int Points,float Mm)
{
    internal static IEnumerable<PoseFinding> Summarize(int slot,string pose,FitReport report)
    {
        if(!report.Checked){yield return new(slot,pose,"unavailable","",0,0);yield break;}
        if(report.Problems.Count==0)yield return new(slot,pose,"clear","",0,0);
        foreach(var p in report.Problems.OrderByDescending(x=>x.SizeMm).Take(12))
            yield return new(slot,pose,p.Kind.ToString(),p.Region.ToString(),p.Points,MathF.Round(p.SizeMm,2));
    }
}

internal sealed record FitContact(int Slot,string Area,int Points);
internal sealed record SetupSuggestion(int Slot,string Type,string Label,Ensemble Look);

internal sealed partial class OutfitDesk
{
    private CancellationTokenSource? _scanStop;
    private Task<PoseFinding[]>? _scan;
    private Ensemble? _scanLook;
    private ClothingIndex? _scanIndex;
    internal PoseFinding[] Findings => _scan is {IsCompletedSuccessfully:true} task && ReferenceEquals(_scanLook,PreviewSettings)
        ? task.Result:[];
    internal string ScanStatus => _contactStatus=="checking" || _scan is {IsCompleted:false} ? "checking" :
        _scan is {IsCompletedSuccessfully:true} || _contactStatus is "done" or "partial" ? "done" :
        _scan!=null || _contactStatus=="unavailable" ? "unavailable":"idle";
    private string? _contactTicket;
    private long _scanExpires,_nextPoll;
    private string _contactStatus="idle";
    internal string ContactStatus=>_contactStatus;
    internal FitContact[] Contacts { get; private set; }=[];

    internal void PollScan()
    {
        if(_contactTicket==null)return;
        long now=Environment.TickCount64;
        if(!CanKeep || !ReferenceEquals(_scanLook,PreviewSettings) || now>_scanExpires || Room.Forma is not { } link)
        { _contactTicket=null; _contactStatus="unavailable"; return; }
        if(_nextPoll>now)return;
        _nextPoll=now+300;
        _contactStatus=link.ReadScan(_contactTicket,out var report);
        if(_contactStatus!="checking")_contactTicket=null;
        Contacts=report.Where(r=>_scanLook!.Pieces.Any(p=>p.Slot==r.Slot)).ToArray();
    }

    internal void CancelScan()
    {
        _contactStatus="idle";
        _contactTicket=null;
        Contacts=[];
        _scanStop?.Cancel();
        _scanStop?.Dispose();
        if(_scan is { } task)_=task.ContinueWith(static t=>_=t.Exception,TaskContinuationOptions.OnlyOnFaulted);
        _scan=null;
        _scanStop=null;
        _scanLook=null;
        _scanIndex=null;
    }

    internal bool StartScan(bool includeForma=true)
    {
        if(!CanKeep || PreviewSettings is not { } target || ScanStatus=="checking")return false;
        CancelScan();
        _scanStop=new(TimeSpan.FromMinutes(3));
        _scanLook=target;
        _scanIndex=Index;
        if(includeForma && Room.Forma?.StartScan() is { } ticket)
        {
            _contactTicket=ticket;_contactStatus="checking";
            _nextPoll=Environment.TickCount64+250;
            _scanExpires=_nextPoll+20000;
        }
        try{_scan=Room.Scan(target,_scanStop.Token);}
        catch(Exception){_scan=null;}
        if(_scan!=null || _contactTicket!=null)return true;
        CancelScan();
        return false;
    }

    // Give only alternatives supported by this mod and this exact outfit. A suggestion
    // needs a separate try-on before it can ever be kept or committed to a collection.
    internal IEnumerable<SetupSuggestion> Corrections(Ensemble outfit)
    {
        var seen=new HashSet<string>();
        foreach(var pick in outfit.Pieces)
        {
            if(!Index.ByKey.TryGetValue(pick.Key,out var item) || (item.PackageMask & Locks)!=0)continue;
            string mod=pick.Key.Mod;
            if(ReferenceEquals(outfit,PreviewSettings) && Room.Mismatch(pick.Slot)!=null)
            {
                var current=BaseFor(outfit,pick)?.Id;
                foreach(var choice in Room.BaseItems(pick.Key).Items.Where(c=>c.Id!=0 && c.Id!=current)
                    .OrderByDescending(c=>c.Id==SetupFor(item)?.BaseItem).Take(4))
                {
                    var next=outfit with {BaseItems=new Dictionary<int,ulong>(outfit.BaseItems){[pick.Slot]=choice.Id}};
                    if(CheckSetup(next)==null)yield return new(pick.Slot,"base",choice.Name,next);
                }
            }
            if(!seen.Add(mod))continue;
            // A package can cover several slots with a single set of option groups.
            var occupied=outfit.Pieces.Where(p=>p.Key.Mod==mod).Select(p=>p.Slot).ToHashSet();
            var affected=Findings.Where(f=>occupied.Contains(f.Slot) && f.Points>0).Select(f=>f.Area)
                .Concat(Contacts.Where(c=>occupied.Contains(c.Slot)).Select(c=>c.Area))
                .Where(a=>!string.IsNullOrWhiteSpace(a)).ToArray();
            foreach(var group in Room.Options(pick.Key))
            {
                var on=outfit.Options.GetValueOrDefault(mod)?.GetValueOrDefault(group.Group)??group.On;
                string[]? values=null;
                if(!group.Multi && Room.Body.Length>0)
                {
                    var matches=group.Choices.Where(v=>Detect.BodyMods.InAll([v]).Contains(Room.Body,StringComparer.OrdinalIgnoreCase) ||
                        v.Equals(Room.Body,StringComparison.OrdinalIgnoreCase)).ToArray();
                    if(matches.Length==1 && !on.Contains(matches[0]))values=matches;
                }
                // Respect manual toggles. Suggest only explicit compatibility or coverage
                // options, never infer a binary meaning from a generic On/Off switch.
                if(values==null && affected.Length>0)
                {
                    bool Useful(string choice)
                    {
                        string label=(group.Group+" "+choice).ToLowerInvariant();
                        bool matches=affected.Any(f=>f.Split(", ").Any(region=>label.Contains(region.TrimEnd('s').ToLowerInvariant())));
                        return matches && (label.Contains("anti-clip") || label.Contains("no clip") ||
                            label.Contains("roomy") || label.Contains("loose")) &&
                            !Words.Terms(choice).Intersect(["off","disable","disabled","remove"]).Any();
                    }
                    var fixes=group.Choices.Where(v=>!on.Contains(v) && Useful(v)).ToArray();
                    if(fixes.Length==1)values=group.Multi?on.Append(fixes[0]).ToArray():fixes;
                }
                if(values==null)continue;
                var proposed=outfit.WithOption(mod,group.Group,values);
                if(CheckSetup(proposed)==null)
                    yield return new(pick.Slot,"option",group.Group+" · "+string.Join(", ",values),proposed);
            }
        }
    }

    internal bool TryCorrection(Ensemble original,SetupSuggestion correction)
    {
        if(!CanKeep || !ReferenceEquals(PreviewSettings,original) || !Corrections(original).Any(c=>c.Look.SameSetup(correction.Look)))return false;
        return UpdatePreview(correction.Look)==null;
    }
}
