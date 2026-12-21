using FormaCloset;
using FormaCloset.Core;
using FormaCloset.Styling;

internal sealed class Room : IOutfitRoom
{
    internal int Previews, Puts, Saves, Keeps, Undos;
    internal readonly Dictionary<PartKey, GarmentPhoto> Photos = new();
    public bool Ready { get; set; } = true;
    public string Problem { get; set; } = "";
    public bool Busy { get; set; }
    public bool Trying { get; private set; }
    public bool CanUndo => Keeps > Undos;
    public string Status => "";
    public bool Failed { get; set; }
    public string? Try(Ensemble outfit, ClothingIndex snapshot, int locks)
    {
        if (snapshot.Validate(outfit.Pieces,new(),locks,false) is { } err) return err;
        Trying = true;
        Previews++;
        return null;
    }
    public void Restore() { Trying = false; Puts++; }
    public bool Keep() { Trying = false; Keeps++; return true; }
    public void Undo() => Undos++;
    public void Save() => Saves++;
    public void Rescan() => Ready = false;
    public void Language(string code) => Loc.SetLanguage(code);
    public GarmentPhoto? Photo(PartKey key) => Photos.GetValueOrDefault(key);
    internal readonly Dictionary<string,PriorityState> PrioritiesByMod=new();
    internal readonly Dictionary<int,string> VisibleSources=new();
    internal PriorityBatch? Range;
    public PriorityPlan? Priorities(PriorityInput input)=>PriorityPlanner.Build(input,m=>PrioritiesByMod.GetValueOrDefault(m));
    public string? Observed(int slot)=>VisibleSources.GetValueOrDefault(slot);
    public PriorityBatch? ReviewRange()=>Range;
    internal string? Missing;
    public string? Mismatch(int slot)=>slot==1?Missing:null;
    internal Func<Ensemble,CancellationToken,Task<PoseFinding[]>>? CheckPoses;
    public Task<PoseFinding[]>? Scan(Ensemble outfit,CancellationToken token)=>CheckPoses?.Invoke(outfit,token);
    public OptionChip[] Groups = [];
    public IReadOnlyList<GameDye> Dyes { get; set; } = [];
    public Dictionary<ulong, ItemRules> Restrictions { get; } = new();
    public ItemRules Rules(ulong id) => Restrictions.GetValueOrDefault(id);
    public string Body { get; set; } = "";
    public DressContext Context { get; set; }
    public FormaCloset.Connection.FormaBridge? Forma { get; set; }
    public FormaCloset.Library.ItemChoice[] Versions = [];
    public (IReadOnlyList<FormaCloset.Library.ItemChoice> Items, int Default) BaseItems(PartKey key) => (Versions,0);
    public OptionChip[] Options(PartKey key) => Groups;
    public bool OpenMod(PartKey key) => true;
}

internal static class Fixture
{
    internal static Garment Item(int n, int slot, string name, string shelf, string kind, string tags = "", string? set = null)
    {
        var key = new PartKey(set ?? $"private-test-folder-{n}",slot == 9 ? Socket.Rings : (Socket)(slot+1));
        var bit = Slots.Bit(slot);
        return new($"g1-{n:x}", key, key, name, "Atelier", shelf, Loc.T(Pieces.BuiltIn.First(p=>p.Id==shelf).Name),kind,
            Words.Terms(tags),FitHint.Unknown,bit,bit,"stable",1,new DateTime(2026,1,1));
    }

    internal static Garment[] Items() =>
    [
        Item(1,1,"Holiday Sweater",Pieces.Top,"sweater","knit festive"),
        Item(2,3,"Angel Skirt",Pieces.Bottoms,"skirt","pleated"),
        Item(3,4,"Gothic Heels",Pieces.Shoes,"heels","gothic"),
        Item(4,0,"Sikkoku Ribbon",Pieces.Head,"bow","ribbon"),
        Item(5,1,"Bnuuy Hoodie",Pieces.Top,"hoodie","cozy"),
        Item(6,4,"Heartlocke Boots",Pieces.Shoes,"boots","leather"),
        Item(7,3,"Jaded Skirt",Pieces.Bottoms,"skirt","casual"),
        Item(8,6,"Blood Vial",Pieces.Necklace,"pendant","chain"),
        Item(9,1,"Coat of Many Colors",Pieces.Top,"coat","formal"),
        Item(10,4,"Simple Boots",Pieces.Shoes,"boots","classic"),
        Item(11,0,"Witch Hat",Pieces.Head,"hat","gothic"),
        Item(12,4,"Skate Shoes",Pieces.Shoes,"sneakers","casual"),
        Item(13,0,"Panda Hat",Pieces.Head,"hat","cozy"),
        Item(14,3,"Brand New Skirt",Pieces.Bottoms,"skirt","classic"),
        Item(15,4,"Marshmallow Shoes",Pieces.Shoes,"shoes","cozy"),
        Item(16,6,"Yami Kawaii",Pieces.Necklace,"necklace","ribbon")
    ];

    internal static OutfitDesk Create(out Room room, Garment[]? items = null)
    {
        var desk = new OutfitDesk(new(), room = new());
        desk.Replace(new(items ?? Items()));
        return desk;
    }

    internal static Pick Pick(Garment garment) => new(garment.Key,Slots.All(garment.SlotsMask).First());
    internal static Ensemble[] Choices(Garment[] g)
    {
        Ensemble Idea(string name, string reason, params int[] numbers) => new(name, reason,
            numbers.Select(i => Pick(g[i-1])).ToArray());
        return [
            Idea("Winter lights","A soft knit with a short skirt and tall boots. The ribbon echoes the skirt and gives the outfit a playful finish.",1,2,6,4),
            Idea("After hours","A long coat, a delicate pendant and simple heels for a dressed-up evening.",9,8,3),
            Idea("Weekend walk","An oversized hoodie with a casual skirt and sneakers. The hat keeps it cozy.",5,7,12,13)
        ];
    }
}
