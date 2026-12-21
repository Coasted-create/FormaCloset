namespace FormaCloset.Styling;

internal sealed record StylistIntent(string Occasion="",string Aesthetic="",int Slot=-1)
{
    internal static readonly Dictionary<string,string[]> Events=new()
    {
        ["evening"]=["evening","formal","elegant","cocktail","gown","heels","silk"],
        ["date"]=["romantic","lace","floral","silk","dress","heels","rose"],
        ["club"]=["glam","leather","heels","metal","mini","contrast","vivid"],
        ["everyday"]=["casual","jeans","hoodie","sneakers","sweater","knit"],
        ["beach"]=["beach","sandals","swim","bikini","summer","light"],
        ["adventure"]=["armor","boots","battle","ranger","adventure","gloves","leather"],
        ["winter"]=["winter","boots","scarf","coat","knit","warm"]
    };
    internal static readonly Dictionary<string,string[]> Aesthetics=new()
    {
        ["elegant"]=["formal","silk","classic","velvet","evening","lace","monochrome"],
        ["cute"]=["cute","kawaii","bow","ribbon","heart","pastel","pink"],
        ["gothic"]=["goth","dark","leather","corset","lace","black","deep"],
        ["romantic"]=["romantic","floral","rose","lace","ribbon","silk"],
        ["minimal"]=["neutral","plain","simple","monochrome","basic"],
        ["street"]=["casual","denim","hoodie","sneakers","street","boots"],
        ["sporty"]=["sporty","gym","sneakers","sports","yoga"]
    };
    internal bool Valid => (Slot==-1 || Slots.Bit(Slot)!=0) &&
        (Occasion=="" || Events.ContainsKey(Occasion)) && (Aesthetic=="" || Aesthetics.ContainsKey(Aesthetic));

    internal int Score(Garment garment,StylePreferences prefs,bool visual)
    {
        bool Has(string term)=>garment.Matches(term,prefs,visual) || visual && PreviewPalette.Matches(garment.Colors,term);
        return 9*Math.Min(3,(Events.GetValueOrDefault(Occasion)??[]).Count(Has))+
            10*Math.Min(3,(Aesthetics.GetValueOrDefault(Aesthetic)??[]).Count(Has));
    }

    internal static string Label(string choice)=>Loc.Language=="de"?choice switch
    {
        "evening"=>"Abend","date"=>"Verabredung","club"=>"Club","everyday"=>"Alltag","beach"=>"Strand",
        "adventure"=>"Abenteuer","winter"=>"Winter","elegant"=>"Elegant","cute"=>"Süß","gothic"=>"Gothic",
        "romantic"=>"Romantisch","minimal"=>"Minimalistisch","street"=>"Streetwear","sporty"=>"Sportlich",_=>choice
    }:choice.Length==0?"":char.ToUpperInvariant(choice[0])+choice[1..];
}

internal sealed partial class OutfitDesk
{
    internal StylistIntent Intent {get;set;}=new();
    internal Ensemble[] Ideas(string query,int seed,bool visuals,StylistIntent intent,Garment? anchor=null,int count=3)
    {
        if(!intent.Valid)return [];
        var picks=Draft.ToList();
        if(anchor!=null && !picks.Any(p=>p.Key==anchor.Key))
        {
            int free=Index.FreeSlot(anchor,picks);
            if(free<0)return [];
            picks.Add(new(anchor.Key,free));
        }
        var looks=OutfitMixer.Make(Index,Preferences,Locks,picks,query,count,seed,visuals,intent);
        return looks.Select(look=>
        {
            // Carry forward explicit anchor choices without giving a local shape
            // reference or linked preview to an assistant.
            if(_draftBase!=null)
            {
                var prior=_draftBase.WithPieces(look.Pieces);
                look=look with{Priorities=prior.Priorities,Options=prior.Options,BaseItems=prior.BaseItems,Dyes=prior.Dyes};
            }
            return WithDefaults(look);
        }).Where(x=>CheckSetup(x)==null).ToArray();
    }
}
