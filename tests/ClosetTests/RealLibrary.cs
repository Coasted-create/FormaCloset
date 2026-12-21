using System.Text.Json;
using System.Diagnostics;
using FormaCloset;
using FormaCloset.Closet;
using FormaCloset.Core;
using FormaCloset.Library;
using FormaCloset.Styling;
using FormaCloset.Game;

internal sealed class FakeLibrary(List<LibPart> parts) : ILibrary
{
    internal readonly Dictionary<string,LibPart[]> Groups = parts.GroupBy(p => p.Key.Mod)
        .ToDictionary(g => g.Key,g => g.ToArray());
    public int Version { get; set; } = 1;
    public LibraryProgress Progress { get; } = new() { Ready=true };
    public IReadOnlyList<LibPart> Parts => parts;
    public IReadOnlyList<LibPart> PartsOf(string mod) => Groups.GetValueOrDefault(mod) ?? [];
    public IReadOnlyCollection<string>? ChangedSince(int version) => null;
    public LibMod? Mod(string directory) => PartsOf(directory).FirstOrDefault()?.Mod;
    public IDetector Detector { get; } = new FormaCloset.Detect.Detector();
    public void Rescan() => Version++;
    public IReadOnlyList<(string Folder,ModHints Hints)> CensusInput() => [];
    public string CacheDirectory => "";
    public void OpenInPenumbra(string mod,string name) => throw new InvalidOperationException();
}

internal sealed class FakeWardrobe : IWardrobe
{
    public int Version { get; private set; } = 1;
    public bool Busy { get; set; }
    public bool Previewing { get; private set; }
    internal IReadOnlyList<TryRequest> Requests = [];
    internal int Permanent;
    public IReadOnlyList<string> ShowingIn(Socket socket) => [];
    public bool IsOn(PartKey part) => false;
    public IReadOnlyDictionary<string,List<string>> CurrentOptions(string mod) => new Dictionary<string,List<string>>();
    public IReadOnlyDictionary<string,List<string>> FittedOptions(string mod) => CurrentOptions(mod);
    public bool OptionsSaved(string mod) => false;
    public int VersionShowing(PartKey part) => -1;
    public string? RingOn(Hands hand) => null;
    public int? CustomizeNow(string key) => null;
    public void Preview(IReadOnlyList<TryRequest> parts) { Requests = parts; Previewing = true; Version++; }
    public void PutBack() { Previewing = false; Version++; }
    public void Keep(Guid step,string description,IReadOnlyList<TryRequest> parts)
    { Permanent++; Previewing=false; Requests=parts; Version++; }
    public void SetOptions(Guid step,string description,PartKey part,IReadOnlyDictionary<string,List<string>> options) => throw new InvalidOperationException();
    public void SetVersion(Guid step,string description,PartKey part,int version) => throw new InvalidOperationException();
    public StepState Step(Guid step) => StepState.Done;
    public void Undo(Guid step) => throw new InvalidOperationException();
    public WardrobeMessage Message => WardrobeMessage.None;
}

/// <summary>Read-only smoke test of the actual installation. It only reports counts. Uses no game services.</summary>
internal static class RealLibrary
{
    internal static void Run(string configs,string mods,string scratch,string? optionMod=null)
    {
        configs = Path.GetFullPath(configs);
        mods = Path.GetFullPath(mods);
        static void Require(bool state,string text) { if (!state) throw new InvalidDataException(text); }
        var dir = Path.Combine(configs,"ModCloset2");
        var config = WardrobeSeed.Create(configs,Console.WriteLine);
        Require(config.Worn.Count==0 && config.Studio.Saved.Count==0,"Ownership crossed");
        Dictionary<string,T> Load<T>(string file) => JsonSerializer.Deserialize<Dictionary<string,T>>(
            File.ReadAllText(Path.Combine(dir,file)))!;
        var cache = Load<ModItems>("library.json");
        var detections = Load<DetectionEntry>("detection.json");
        var player = new PlayerInfo(801,"Miqote",1,7,"offline");
        List<LibPart> parts = [];
        var detector = new FormaCloset.Detect.Detector();
        int resolved = 0, matched = 0, indexed = 0;
        var watch = Stopwatch.StartNew();
        foreach (var (mod,items) in cache)
        {
            var folder = ModFolder.Resolve(mods,mod);
            if (folder == null || new DirectoryInfo(folder).LinkTarget != null) continue;
            resolved++;
            var facts = ModFolder.ReadFacts(folder, _ => true);
            if (facts.Stamp != items.Stamp || facts.Broken) continue;
            matched++;
            var entry = detections.GetValueOrDefault(mod);
            bool use = DetectionKey.Valid(entry,facts.Stamp,detector.Version);
            if (use) indexed++;
            var lib = new LibMod { Directory=mod,Name="Sample piece",Facts=facts,Items=items,Detection=use ? entry!.Detection : null };
            parts.AddRange(PartBuilder.Build(lib,player));
        }
        Console.WriteLine($"Read-only files: {cache.Count} cached mods, {resolved} folders, {matched} matching definitions, {indexed} current detections. {parts.Count} parts. {watch.ElapsedMilliseconds} ms");
        Require(parts.Count > 10,"Insufficient real data");
        var library = new FakeLibrary(parts);
        var wardrobe = new FakeWardrobe();
        List<string> errors=[];
        var sandbox = Path.Combine(scratch, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        using var session = new ClosetSession(library,wardrobe,config.Closet,()=>{},log:m => errors.Add(m))
        {
            PhotoFolder=Path.Combine(sandbox,"photos"), PreviousPhotos=Path.Combine(dir,"photos"),
            PhotoMaker = new FormaCloset.Photo.PhotoMaker(), PhotosWait = ()=>true, PhotoRace=()=>801
        };
        session.Update();
        watch.Restart();
        var rows = session.StudioClothing();
        long prep = watch.ElapsedMilliseconds;
        watch.Restart();
        var index = ClothingIndex.Build(rows,"Rue",1);
        var historyPath = Path.Combine(configs,"FormaCloset","suggestion-history.json");
        if (File.Exists(historyPath))
        {
            var history = new SuggestionHistory(historyPath);
            Require(!history.Failed,"History could not be read");
            int compatible = history.Entries.Count(e => Ensemble.Restore(e) is { } look &&
                index.Validate(look.Pieces,config.Studio,0,false)==null);
            Console.WriteLine($"History validation: {compatible}/{history.Entries.Count} complete looks");
            int checkedLooks=0;
            var slotModels=new int[10];
            foreach(var entry in history.Entries)
            {
                if(Ensemble.Restore(entry) is not { } target || index.Validate(target.Pieces,config.Studio,0,false)!=null)continue;
                Array.Clear(slotModels);
                foreach(var pick in target.Pieces)
                {
                    var route=rows.First(p=>p.Part.Key==pick.Key).Part;
                    int version=session.DefaultVersion(route);
                    var item=target.BaseItems.TryGetValue(pick.Slot,out var itemId)?
                        route.Versions.FirstOrDefault(c=>c.Id==itemId):route.Versions.ElementAtOrDefault(version);
                    slotModels[pick.Slot]=item?.SetId??0;
                }
                var request=new PriorityInput(index,target,config.Studio.Priorities,0,slotModels);
                PriorityState Simulate(string key)=>new(true,1100+key.Length);
                var result=PriorityPlanner.Build(request,Simulate);
                Require(result!=null && result.Rows.Length==target.Pieces.Select(p=>p.Key.Mod).Distinct().Count() &&
                    result.Rows.All(r=>r.Package.Clothing) && result.Matches(PriorityPlanner.Build(request,Simulate)!),
                    "History planning must be deterministic and use one value per clothing mod");
                checkedLooks++;
            }
            Console.WriteLine($"PASS {checkedLooks} priority plans on compatible local history with simulated priorities, {index.Priorities.EssentialCount} non-clothing or excluded packages outside management");
            var problems=history.Entries.Select(Ensemble.Restore).OfType<Ensemble>().SelectMany(l=>l.Pieces)
                .Where(p=>!index.ByKey.TryGetValue(p.Key,out var garment) || !garment.Fits(p.Slot))
                .Distinct().GroupBy(p=>
                {
                    if (!cache.TryGetValue(p.Key.Mod,out var mod)) return "not_cached";
                    var folder=ModFolder.Resolve(mods,p.Key.Mod);
                    if (folder==null) return "removed_or_renamed";
                    if (ModFolder.ReadFacts(folder,_=>true).Stamp!=mod.Stamp) return "definition_changed";
                    var row=rows.FirstOrDefault(r=>r.Part.Key==p.Key);
                    if (row.Part==null) return "route_unavailable";
                    if (row.Shelf==Pieces.Hidden) return "hidden";
                    if (!row.Part.FitsMe) return "simulated_body";
                    if (ClothingIndex.Package(row.Part.Mod)==0) return "mixed_mod";
                    if (row.Part.Versions.Count==0) return "missing_base";
                    return "filtered";
                });
            Console.WriteLine("History issues by unique route: "+string.Join(" ",problems.Select(g=>$"{g.Key}={g.Count()}")));
        }
        Console.WriteLine($"Seed shelves {config.Closet.Shelves.Count}, hidden {config.Closet.Hidden.Count}, fit choices {config.Closet.FitChoices.Count}, photo round {config.Closet.PhotoRedo}");
        Console.WriteLine("Exclusions: " + string.Join(" ",rows.Where(row=>!index.ByKey.ContainsKey(row.Part.Key))
            .GroupBy(row=>row.Part.Versions.Count==0 ? "no_item" : row.Part.Mod.Detection?.Problems.Count>0 ? "detector_warning" :
                row.Shelf == Pieces.Hidden ? "hidden" : Pieces.IsBodyPiece(row.Shelf) || Pieces.IsBodyPiece(row.Part.Info.Piece) ? "body" :
                ClothingIndex.Package(row.Part.Mod)==0 ? "mixed" : "other").Select(group=>$"{group.Key}={group.Count()}")));
        var rejected = rows.Where(r=>ClothingIndex.Package(r.Part.Mod)==0).Select(r=>r.Part.Mod).Distinct().ToList();
        Console.WriteLine("Mixed definitions: "+string.Join(" ",rejected.GroupBy(m=>string.Join("+",m.Facts!.Files.Keys
            .Concat(m.Detection?.Parts.Select(p=>p.Socket) ?? []).Concat(m.Facts.DefaultSockets)
            .Concat(m.Facts.Groups.SelectMany(g=>g.Sockets)).Where(s=>!ClothingIndex.IsGear(s)).Distinct().Order()))
            .OrderByDescending(g=>g.Count()).Take(10).Select(g=>$"{g.Key}={g.Count()}")));
        var extra = rejected.Where(m=>m.Facts!.Files.ContainsKey(Socket.Other)).Select(m=>ModFolder.ReadDefinition(m.Facts!.Folder)).SelectMany(d=>
            d.Default.Paths.Concat(d.Groups.SelectMany(g=>g.Options.SelectMany(o=>o.Files.Paths).Concat(g.Containers.SelectMany(c=>c.Paths)))))
            .Where(p=>GamePaths.SocketOf(p)==Socket.Other).Select(p=>p.Replace('\\','/').ToLowerInvariant()).ToList();
        Console.WriteLine("Helper file types: "+string.Join(" ",extra.GroupBy(s=>string.Join("/",s.Split('/').Take(2))+Path.GetExtension(s))
            .OrderByDescending(g=>g.Count()).Take(15).Select(g=>$"{g.Key}={g.Count()}")));
        Console.WriteLine($"Index: {rows.Length} placed, {index.All.Length} safe routes, {index.Shelves.Count} shelves. Snapshot {prep} ms, worker {watch.ElapsedMilliseconds} ms.");
        Console.WriteLine("Slot counts: "+string.Join(" ",Enumerable.Range(0,10).Select(n=>$"{Slots.Names[n]}={index.All.Count(g=>g.Fits(n))}")));
        var allowed = index.All.Count(g => ClothingIndex.Eligible(g,config.Studio,0,[]));
        Require(allowed > 10 && index.All.All(g=>ClothingIndex.IsGear(g.Key.Socket) && !config.Closet.Hidden.Contains(g.StorageKey)),"Clothing filtering failed");
        var ideas = OutfitMixer.Make(index,config.Studio,0,[],"evening",3,470);
        Console.WriteLine($"Usable with simulated body tag: {allowed}, combinations {ideas.Length}, sizes {string.Join(',',ideas.Select(i=>i.Pieces.Length))}");
        Require(ideas.Length>0,"No ideas");
        if(optionMod != null)
        {
            var garment=index.All.First(p=>p.Key.Mod==optionMod && p.Fits(1));
            var options=session.StudioOptions(garment.Key);
            var preview=new Ensemble("Test","",[new(garment.Key,1)]);
            Require(options.Length>0 && session.StudioTry(preview,index,0,null,wardrobe.Preview),"Try test mod");
            var part=library.PartsOf(garment.Key.Mod).Single(p=>p.Key==garment.Key);
            var chosen=part.Versions[wardrobe.Requests.Single().Version];
            Console.WriteLine($"Automatic body item {chosen.Name} ({chosen.Id}), model {chosen.SetId}-{chosen.Model>>16}, {part.Versions.Count} versions.");
            foreach(var alternative in part.Versions)
            {
                var manual=preview with {BaseItems=new(){{1,alternative.Id}}};
                Require(session.StudioTry(manual,index,0,preview,wardrobe.Preview) &&
                    part.Versions[wardrobe.Requests.Single().Version].Id==alternative.Id,"Manual base item");
                preview=manual;
            }
            if(File.Exists(historyPath))
            {
                foreach(var saved in new SuggestionHistory(historyPath).Entries)
                {
                    if(Ensemble.Restore(saved) is not { } past || !past.Pieces.Any(p=>p.Key==garment.Key) ||
                        index.Validate(past.Pieces,config.Studio,0,false)!=null) continue;
                    Require(session.StudioTry(past,index,0,preview,wardrobe.Preview),"History preview");
                    var actual=part.Versions[wardrobe.Requests.Single(r=>r.Key==garment.Key).Version];
                    Console.WriteLine($"Restored {past.Pieces.Length}-piece look chooses {actual.Name} ({actual.Id})");
                    preview=past;
                }
            }
            var clean=new Ensemble("Test","",[new(garment.Key,1)]);
            Require(session.StudioTry(clean,index,0,preview,wardrobe.Preview),"Reset base item");
            preview=clean;
            foreach(var group in options)
            {
                var pick=group.Multi ? group.Choices.Except(group.On).ToArray() : [group.Choices.Last()];
                var next=preview.WithOption(optionMod,group.Group,pick);
                Require(session.StudioTry(next,index,0,preview,wardrobe.Preview),"Option preview failed");
                Require(wardrobe.Requests.Single().Options![group.Group].SequenceEqual(pick),"Option missing");
                Require(session.StudioOptions(garment.Key).Single(g=>g.Group==group.Group).On.SequenceEqual(pick),"Stale controls");
                preview=next;
            }
            Console.WriteLine($"PASS {options.Length} installed option groups, {options.Sum(g=>g.Choices.Count)} choices. Simulated wardrobe.");
            session.PutBack();
        }
        foreach(var look in ideas)
        {
            Require(index.Validate(look.Pieces,config.Studio,0)==null,"Invalid idea");
            Require(session.StudioTry(look,index,0,null,wardrobe.Preview),"Try request failed");
            Require(wardrobe.Requests.Count==look.Pieces.Length && wardrobe.Requests.All(q=>!q.Nothing && ClothingIndex.IsGear(q.Key.Socket)),
                "Extraneous changes");
            session.PutBack();
        }
        Require(wardrobe.Permanent==0,"Preview persisted");
        var looks = PreviousLook.Read(Path.Combine(dir,"looks.json"));
        var resolvedLooks = looks.Select(old=>old.Resolve(index,0)).ToArray();
        Console.WriteLine($"Legacy clothing looks: {looks.Length}, {resolvedLooks.Count(r=>r.Look.Pieces.Length>0)} usable, {resolvedLooks.Count(r=>r.Skipped==0)} complete");
        var pictures = new PhotoStore(Path.Combine(dir,"photos"),"1.0.0.0");
        pictures.Load();
        var generated = index.All.Where(g=>pictures.Index.TryGetValue(g.StorageKey,out var e) && GarmentPhoto.Resolve(pictures.Folder,g.Key,e)!=null).ToArray();
        var readable = generated.Take(25).Count(g=>GarmentPhoto.Resolve(pictures.Folder,g.Key,pictures.Index[g.StorageKey])!.Read()!=null);
        for (int i=0;i<80;i++)
        {
            session.Update();
            if(generated.Take(60).Any(g=>session.GeneratedPhoto(library.PartsOf(g.Key.Mod).First(p=>p.Key==g.Key))!=null)) break;
            Thread.Sleep(35);
        }
        var shared = index.All.Count(g=>session.GeneratedPhoto(library.PartsOf(g.Key.Mod).First(p=>p.Key==g.Key))!=null);
        Console.WriteLine($"Eligible thumbnail paths {generated.Length}, {readable}/25 sample files readable, {shared} matched live photo stamps.");
        Require(readable>0 && shared>0, "No usable cached photos");
        var sampler = new PreviewSampler();
        var desk = new OutfitDesk(config.Studio, new Room());
        desk.Replace(index);
        GarmentPhoto? Locate(PartKey key) => session.GeneratedPhoto(library.PartsOf(key.Mod).First(part=>part.Key==key));
        watch.Restart();
        do {
            sampler.Update(desk,Locate);
            if(!desk.ReadingColors) break;
            Thread.Sleep(2);
        } while (watch.Elapsed < TimeSpan.FromSeconds(60));
        var count=index.All.Count(g=>g.Colors.Length>0);
        Require(count>0 && !desk.ReadingColors && index.All.All(item=>item.Colors.Length<=3),"Palette scan did not finish");
        var colors=PreviewPalette.Families.Select(name=>(name,total:index.Search(new(Color:name),config.Studio,0,false,0,10).Total));
        Console.WriteLine($"Estimated preview colors on {count} routes after {watch.ElapsedMilliseconds} ms with simulated frames. "+
            string.Join(" ",colors.Select(c=>$"{c.name}={c.total}")));
        Require(errors.Count==0,errors.FirstOrDefault()??"Unexpected errors");
        Console.WriteLine("PASS installed wardrobe cache with a simulated player, equipment and IPC");
    }
}
