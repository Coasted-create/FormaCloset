using System.Text.Json;
using System.Text.Json.Serialization;

namespace FormaCloset.Styling;

// An interchange document, never a serialised SavedOutfit. It has no field for
// mod directory, location, character ID, shape ID, album data, notes or file paths.
internal sealed record RecipePart(int Slot,string Name,string Maker,string Kind,ulong Base,DyePair Dye,
    Dictionary<string,string[]>? Groups);
internal sealed record OutfitRecipe(int Version,string Angle,RecipePart[] Items,OutfitFit Fit=default)
{
    internal const string Prefix="CLOSET2:";
    private static readonly JsonSerializerOptions Settings=new()
    {
        MaxDepth=8,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    private static bool Label(string? s,int max)=>s!=null && s.Length<=max && !s.Contains("..") &&
        !s.Contains('\\') && !s.Contains(":/") && !s.StartsWith('/') && !s.Contains("//") &&
        !s.Any(char.IsControl) && Words.Plain(s,max)==s;
    private static bool Valid(RecipePart? p)=>p!=null && Slots.Bit(p.Slot)!=0 && Label(p.Name,112) &&
        p.Name.Length>0 && Label(p.Maker,52) && Label(p.Kind,48) && (p.Groups==null ||
        p.Groups.Count<=96 && p.Groups.All(g=>Label(g.Key,200) && g.Key.Length>0 && g.Value is {Length:<=64} &&
            g.Value.All(v=>Label(v,200))));

    internal static string? Share(Ensemble selected,ClothingIndex index)
    {
        var items=new List<RecipePart>();
        var included=new HashSet<string>();
        foreach(var pick in selected.Pieces)
        {
            if(!index.ByKey.TryGetValue(pick.Key,out var item))return null;
            var part=new RecipePart(pick.Slot,item.Name,item.Author,item.Kind,selected.BaseItems.GetValueOrDefault(pick.Slot),
                selected.Dyes.GetValueOrDefault(pick.Slot),included.Add(pick.Key.Mod)?selected.Options.GetValueOrDefault(pick.Key.Mod):null);
            if(!Valid(part))return null;
            items.Add(part);
        }
        if(items.Count is <1 or >10 || !Lookbook.Angle(selected.Angle))return null;
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new OutfitRecipe(1,selected.Angle,items.ToArray(),selected.Fit),Settings);
        return bytes.Length>96000 ? null : Prefix+Convert.ToBase64String(bytes);
    }

    internal static Ensemble? Resolve(string? code,OutfitDesk desk,out string issue)
    {
        issue="invalid_recipe";
        if(code==null || code.Length>128008 || !code.StartsWith(Prefix,StringComparison.Ordinal))return null;
        OutfitRecipe? value;
        try
        {
            var bytes=Convert.FromBase64String(code[Prefix.Length..]);
            value=JsonSerializer.Deserialize<OutfitRecipe>(bytes,Settings);
        }
        catch(Exception ex) when(ex is JsonException or FormatException or ArgumentException){return null;}
        if(value is not {Version:1,Items.Length:>=1 and <=10} || !Lookbook.Angle(value.Angle) ||
            !value.Fit.Valid || !value.Items.All(Valid) || value.Items.DistinctBy(p=>p.Slot).Count()!=value.Items.Length)return null;
        var result=new Ensemble(Loc.Language=="de"?"Importiertes Outfit":"Imported outfit","",[]){Angle=value.Angle,Fit=value.Fit};
        var groups=new HashSet<string>();
        foreach(var item in value.Items)
        {
            var id=new GarmentIdentity(item.Name,item.Maker,item.Kind,"");
            var pool=desk.Index.All.Where(g=>g.Fits(item.Slot) && id.SameItem(g)).Take(2).ToArray();
            if(pool.Length!=1){issue=pool.Length==0?"unavailable_item":"ambiguous_recipe";return null;}
            var key=pool[0].Key;
            result=result with {Pieces=[..result.Pieces,new(key,item.Slot)]};
            if(item.Base!=0)result.BaseItems[item.Slot]=item.Base;
            if(item.Dye!=default)result.Dyes[item.Slot]=item.Dye;
            if(item.Groups!=null)
            {
                if(!groups.Add(key.Mod))return null;
                foreach(var (group,options) in item.Groups)result=result.WithOption(key.Mod,group,options);
            }
        }
        var error=desk.Index.Validate(result.Pieces,desk.Preferences,desk.Locks)??desk.CheckSetup(result);
        if(error!=null){issue=error;return null;}
        issue="";
        return result;
    }
}
