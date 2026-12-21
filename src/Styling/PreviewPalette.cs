using System.Buffers.Binary;
using System.Numerics;
using FormaCloset.Photo;
using PhotoStage = FormaCloset.Photo.Studio;

namespace FormaCloset.Styling;

internal readonly record struct Swatch(string Name, uint Rgb, int Percent)
{
    internal string Hex => $"#{Rgb:X6}";
    internal string LocalName => PreviewPalette.Label(Name);
}

/// <summary>
/// Read only thumbnails made by this closet's baseline JPEG writer. The DC value gives each
/// block's mean color without a texture, a GPU readback or a general image decoder.
/// Treat every result as a hint about a preview. The actual dyed item may be different.
/// </summary>
internal static class PreviewPalette
{
    internal static readonly string[] Families =
        ["black","gray","white","beige","brown","red","pink","orange","yellow","green","teal","blue","purple"];
    private static readonly string[] German =
        ["Schwarz","Grau","Weiß","Beige","Braun","Rot","Rosa","Orange","Gelb","Grün","Türkis","Blau","Lila"];
    internal static readonly uint[] Examples =
        [0x252731,0x969da7,0xf5f2ef,0xe2caa5,0x996145,0xd64452,0xef8fb6,0xff8849,0xf7cd51,0x60b365,0x51c4bf,0x5391ea,0xab77dc];
    internal static string Label(string name) =>
        Loc.Language == "de" && Array.IndexOf(Families,name) is var i and >= 0 ? German[i] :
        name.Length == 0 ? name : char.ToUpperInvariant(name[0])+name[1..];
    internal static bool Matches(Swatch[] chips,string term)
    {
        if(chips.Length==0) return false;
        foreach(var c in chips)
            if (string.Equals(c.Name,term,StringComparison.OrdinalIgnoreCase) ||
                string.Equals(German[Array.IndexOf(Families,c.Name)],term,StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // Only the two dimensions can differ from the writer's standard header. This also
    // enforces our Huffman tables, sampling and quantization. Ignore all other formats.
    private static readonly byte[] Reference=new JpegWriter().Encode([0,0,0,255],1,1);
    private static readonly int Dimensions=Reference.AsSpan().IndexOf((ReadOnlySpan<byte>)[255,192,0,17,8])+5;
    private static readonly int Scan=Reference.AsSpan().IndexOf((ReadOnlySpan<byte>)[255,218,0,12])+14;
    private static readonly int Quant=Reference.AsSpan().IndexOf((ReadOnlySpan<byte>)[255,219,0,132,0])+5;

    private ref struct Blocks(ReadOnlySpan<byte> source)
    {
        private readonly ReadOnlySpan<byte> data=source;
        private int _byte=0,_bits,_value;
        private int Bits(int n)
        {
            while(_bits<n)
            {
                if(_byte>=data.Length) throw new InvalidDataException();
                int b=data[_byte++];
                if(b==255 && (_byte>=data.Length || data[_byte++]!=0)) throw new InvalidDataException();
                _value=(_value<<8)|b;
                _bits+=8;
            }
            _bits-=n;
            return (_value>>_bits)&((1<<n)-1);
        }
        private int Symbol(byte[] counts,byte[] values)
        {
            int prefix=0,start=0;
            foreach(int count in counts)
            {
                prefix=(prefix<<1)|Bits(1);
                if(prefix<count) return values[start+prefix];
                prefix-=count;
                start+=count;
            }
            throw new InvalidDataException();
        }
        internal int Mean(bool y,int previous)
        {
            int n=Symbol(y?JpegWriter.DcLumaBits:JpegWriter.DcChromaBits,JpegWriter.DcValues);
            int raw=Bits(n);
            int dc=previous+(n!=0 && raw<(1<<(n-1)) ? raw-((1<<n)-1) : raw);
            if(Math.Abs(dc)>1024) throw new InvalidDataException();
            for(int i=1;i<64;)
            {
                int next=Symbol(y?JpegWriter.AcLumaBits:JpegWriter.AcChromaBits,
                    y?JpegWriter.AcLumaValues:JpegWriter.AcChromaValues);
                if(next==0) break;
                i+=1+(next>>4);
                if(i>64) throw new InvalidDataException();
                Bits(next&15);
            }
            return dc;
        }
    }

    internal static Swatch[] Analyze(ReadOnlySpan<byte> jpeg)=>Describe(jpeg).Colors;

    internal static VisualSignature Describe(ReadOnlySpan<byte> jpeg)
    {
        int[] cells=new int[16];
        double sum=0,squared=0,saturation=0;
        if (jpeg.Length is < 610 or > GarmentPhoto.MaxBytes || jpeg[^2]!=255 || jpeg[^1]!=217 ||
            !jpeg[..Dimensions].SequenceEqual(Reference.AsSpan(0,Dimensions)) ||
            !jpeg[(Dimensions+4)..Scan].SequenceEqual(Reference.AsSpan(Dimensions+4,Scan-Dimensions-4))) return VisualSignature.Empty;
        int h=BinaryPrimitives.ReadUInt16BigEndian(jpeg[Dimensions..]);
        int w=BinaryPrimitives.ReadUInt16BigEndian(jpeg[(Dimensions+2)..]);
        if(w is < 32 or > 1024 || h is < 32 or > 1024) return VisualSignature.Empty;
        var reader=new Blocks(jpeg[Scan..^2]);
        int dc=0, cb=0, cr=0, total=0;
        var counts=new int[Families.Length];
        var sums=new Vector3[Families.Length];
        bool light=false;
        Span<float> luminance=stackalloc float[4];
        try
        {
            for(int y=0;y<h;y+=16)
            for(int x=0;x<w;x+=16)
            {
                for(int k=0;k<4;k++)
                {
                    dc=reader.Mean(true,dc);
                    luminance[k]=128+dc*Reference[Quant]/8f;
                }
                cb=reader.Mean(false,cb);
                cr=reader.Mean(false,cr);
                float blue=cb*Reference[Quant+65]/8f, red=cr*Reference[Quant+65]/8f;
                var chroma=new Vector3(1.402f*red,-.344136f*blue-.714136f*red,1.772f*blue);
                if(x==0 && y==0) light=luminance[0]>42;
                var center=light ? PhotoStage.LightCentre : PhotoStage.BackgroundCentre;
                var edge=light ? PhotoStage.LightEdge : PhotoStage.BackgroundEdge;
                float dx=(x+8f)/w-.5f,dy=((y+8f)/h-.46f)*1.1f;
                var bg=Vector3.Lerp(center,edge,Math.Min(1,MathF.Sqrt(dx*dx+dy*dy)/.62f));
                var rgbBg=new Vector3(PhotoStage.ToByte(bg.X),PhotoStage.ToByte(bg.Y),PhotoStage.ToByte(bg.Z));
                for(int k=0;k<4;k++)
                {
                    if(x+(k&1)*8>=w || y+(k>>1)*8>=h) continue;
                    var rgb=Vector3.Clamp(new Vector3(luminance[k])+chroma,Vector3.Zero,new(255));
                    if(Vector3.DistanceSquared(rgb,rgbBg)<680) continue;
                    // The studio's mannequin is violet-tinted gray and can cover
                    // more of a leg preview than the skirt itself. Ignore that tint.
                    if(rgb.Y is > 55 and < 197 && rgb.X-rgb.Y is > 3 and < 20 &&
                       rgb.Z-rgb.Y is > 7 and < 24 && rgb.Z-rgb.X is >= -3 and < 13) continue;
                    int family=Classify(rgb.X,rgb.Y,rgb.Z);
                    cells[Math.Min(3,(y+(k>>1)*8)*4/h)*4+Math.Min(3,(x+(k&1)*8)*4/w)]++;
                    float luma=luminance[k];
                    sum+=luma;
                    squared+=luma*luma;
                    saturation+=Math.Max(rgb.X,Math.Max(rgb.Y,rgb.Z))-Math.Min(rgb.X,Math.Min(rgb.Y,rgb.Z));
                    sums[family]+=rgb;
                    counts[family]++;
                    total++;
                }
            }
        }
        catch(InvalidDataException) { return VisualSignature.Empty; }
        if(total<4) return VisualSignature.Empty;
        var palette=Enumerable.Range(0,counts.Length).Where(i=>counts[i]>=total*(i>=5 ? .105f : .15f)).OrderByDescending(i=>counts[i])
            .Take(3).Select(i=>{
                var c=Vector3.Round(sums[i]/counts[i]);
                return new Swatch(Families[i],(uint)c.X<<16|(uint)c.Y<<8|(uint)c.Z,
                    (int)Math.Round(counts[i]*100.0/total));
            }).ToArray();
        return VisualSignature.From(palette,counts,cells,((w+7)/8)*((h+7)/8),total,sum,squared,saturation);
    }

    // Neutral shadows, then broad HSV hue families. These are deliberately approximate.
    private static int Classify(float r,float g,float b)
    {
        var max=Math.Max(r,Math.Max(g,b));
        var min=Math.Min(r,Math.Min(g,b));
        float d=max-min;
        if(max<46 || max<76 && d<21) return 0;
        if(d<=max*.145f+2) return min>=176 ? 2 : 1;
        float hue=60*(max==r ? (g-b)/d : max==g ? 2+(b-r)/d : 4+(r-g)/d);
        if(hue<0) hue+=360;
        if(hue>=335 || hue<15) return r>160 && d/max<.36f || hue is >=335 and <348 && r>=172 ? 6 : 5;
        if(hue<54)
        {
            if(d/max<.40f && r>138) return 3;
            if(r<157) return 4;
            return hue<41 ? 7 : 8;
        }
        if(hue<75) return 8;
        if(hue<158) return 9;
        if(hue<190) return 10;
        if(hue<253) return 11;
        return hue>=302 && r>147 ? 6 : 12;
    }
}
