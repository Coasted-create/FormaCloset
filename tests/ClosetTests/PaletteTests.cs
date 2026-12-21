using FormaCloset.Photo;
using FormaCloset.Styling;
using static LogicTests;

internal static class PaletteTests
{
    internal static void Run()
    {
        int initial=Checks;
        var writer=new JpegWriter();
        const int w=128,h=128;
        var pixels=new byte[w*h*4];
        byte[] Image(uint color,bool light=false,bool empty=false,bool dummy=false)
        {
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                float dx=(x+.5f)/w-.5f, dy=((y+.5f)/h-.46f)*1.1f;
                var bg=System.Numerics.Vector3.Lerp(light ? Studio.LightCentre : Studio.BackgroundCentre,
                    light ? Studio.LightEdge : Studio.BackgroundEdge,Math.Min(1,MathF.Sqrt(dx*dx+dy*dy)/.62f));
                bool cloth=!empty && x is >=32 and <96 && y is >=32 and <96;
                uint c=cloth ? color : dummy && y>=96 ? 0xa59babU :
                   (uint)Studio.ToByte(bg.X)<<16|(uint)Studio.ToByte(bg.Y)<<8|Studio.ToByte(bg.Z);
                int offset=(y*w+x)*4;
                pixels[offset]=(byte)(c>>16);
                pixels[offset+1]=(byte)(c>>8);
                pixels[offset+2]=(byte)c;
                pixels[offset+3]=255;
            }
            return writer.Encode(pixels,w,h);
        }
        foreach(var light in new[]{true,false})
        {
            Require(PreviewPalette.Analyze(Image(0,light,true)).Length==0,"Blank background");
            foreach(var (name,code) in PreviewPalette.Families.Zip(PreviewPalette.Examples))
            {
                var detected=PreviewPalette.Analyze(Image(code,light,dummy:true));
                Require(detected.Length==1 && detected[0].Name==name,"Expected "+name+" saw "+string.Join(',',detected));
            }
        }
        var jpeg=Image(0xdf2344);
        Require(PreviewPalette.Analyze(jpeg.AsSpan(0,400)).Length==0,"Truncation");
        var bad=jpeg.ToArray();
        bad[160]=255;bad[159]=254;
        Require(PreviewPalette.Analyze(bad).Length==0,"Unsupported dimensions rejected");
        bad=jpeg.ToArray();
        bad[400]^=17;
        Require(PreviewPalette.Analyze(bad).Length==0,"Unrecognized writer header rejected");
        var random=new Random(771);
        for(int i=0;i<100;i++)
        {
            bad=jpeg.ToArray();
            random.NextBytes(bad.AsSpan(607,bad.Length-609));
            _=PreviewPalette.Analyze(bad);
        }
        var items=Fixture.Items();
        var index=new ClothingIndex(items);
        items[0].Colors=PreviewPalette.Analyze(jpeg);
        Require(index.Search(new(Color:"red"),new(),0,false,0,20).Results.Single()==items[0],"Color filter");
        Require(PreviewPalette.Matches(items[0].Colors,"Rot") && !PreviewPalette.Matches(items[0].Colors,"blue"),"German color term");
        Require(OutfitMixer.Make(index,new(),0,[],"red",1,100,true)[0].Pieces.Contains(Fixture.Pick(items[0])),"Color mixer");
        items[0].Vision=PreviewPalette.Describe(jpeg);
        items[4].Vision=PreviewPalette.Describe(jpeg);
        items[8].Vision=PreviewPalette.Describe(Image(0x1344df));
        Require(items[0].Vision.Ready && items[0].Vision.Tags.Contains("vivid") && items[0].Vision.Tags.Contains("monochrome"),
            "Visual tags computed from the thumbnail");
        Require(index.Search(new(Similar:items[0].Id),new(),0,false,0,20).Results.First()==items[4],
            "Palette and shape produce a visual match");
        Require(index.Search(new(Similar:items[0].Id),new(),0,true,0,20).Total==0 &&
            index.Search(new(Query:"vivid"),new(),0,true,0,20).Total==0,"Image features require photo access");
        Console.WriteLine($"PASS {Checks-initial} preview color checks, 100 damaged thumbnail samples");
    }
}
