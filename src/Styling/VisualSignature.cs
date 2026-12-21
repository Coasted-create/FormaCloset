namespace FormaCloset.Styling;

/// <summary>Coarse thumbnail descriptor. Never treat a preview mannequin or a sampled
/// color as proof of the item's material, transparency, dye or equipped shape.</summary>
internal sealed record VisualSignature(Swatch[] Colors,float[] Hue,float[] Layout,string[] Tags)
{
    internal static readonly VisualSignature Empty=new([],[],[],[]);
    internal bool Ready=>Layout.Length==16 && Hue.Length==PreviewPalette.Families.Length;

    internal static VisualSignature From(Swatch[] colors,int[] counts,int[] cells,int blockCount,int total,
        double brightness,double squared,double saturation)
    {
        if(total<4 || blockCount<=0)return Empty;
        var hist=counts.Select(x=>MathF.Sqrt((float)x/total)).ToArray();
        var rows=cells.Select(x=>MathF.Sqrt((float)x/total)).ToArray();
        var tags=new List<string>();
        double mean=brightness/total;
        double contrast=Math.Sqrt(Math.Max(0,squared/total-mean*mean));
        if(mean<85)tags.Add("deep");
        if(mean>175)tags.Add("light");
        if(contrast>58)tags.Add("contrast");
        if(saturation/total>90)tags.Add("vivid");
        if(saturation/total<23)tags.Add("neutral");
        else if(saturation/total<75 && mean>155)tags.Add("pastel");
        if(counts.Max()>=total*.83f)tags.Add("monochrome");
        else if(counts.Count(n=>n>total*.14f)>=3)tags.Add("multicolor");
        int top=cells.Take(4).Sum(), bottom=cells.Skip(12).Sum();
        if(total>=20 && bottom>top*2 && bottom>total*.25f)tags.Add("flared");
        if(total*1f/blockCount<.14f)tags.Add("sparse");
        return new(colors,hist,rows,tags.ToArray());
    }

    internal static float Similarity(Garment a,Garment b)
    {
        static float Overlap(float[] first,float[] second)
        {
            float sum=0;
            for(int i=0;i<first.Length;i++)sum+=first[i]*second[i];
            return Math.Clamp(sum,0,1);
        }
        float detail=a.Kind.Length!=0 && a.Kind==b.Kind?.18f:0;
        if(a.Shelf==b.Shelf)detail+=.10f;
        if(a.Suggestions.Intersect(b.Suggestions).Any())detail+=.05f;
        if(a.Vision.Ready && b.Vision.Ready)
            return detail+.45f*Overlap(a.Vision.Hue,b.Vision.Hue)+.22f*Overlap(a.Vision.Layout,b.Vision.Layout);
        return detail+(a.Colors.Any(c=>b.Colors.Any(d=>d.Name==c.Name))?.22f:0);
    }

    internal static string Label(string tag) => Loc.Language!="de"?tag:tag switch
    {
        "deep"=>"dunkel","light"=>"hell","vivid"=>"leuchtend","pastel"=>"Pastell","neutral"=>"neutral",
        "contrast"=>"kontrastreich","multicolor"=>"mehrfarbig","monochrome"=>"einfarbig","flared"=>"ausgestellt",
        "sparse"=>"filigran",_=>tag
    };
}
