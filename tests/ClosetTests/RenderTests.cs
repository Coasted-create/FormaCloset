// Adapted for Forma Closet from the Forma ImGui smoke harness (Apache-2.0).
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using FormaCloset;
using FormaCloset.Studio;
using FormaCloset.Styling;
using FormaCloset.Connection;
using Theme = FormaCloset.Studio.Theme;

internal static unsafe class RenderTests
{
    private static void Property(object target, string key, object value)
        => target.GetType().GetField("<" + key + ">k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target,value);
    public class FaceProxy : DispatchProxy
    {
        public ImFontPtr Face;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name == "Push") { ImGui.PushFont(Face); return new FontScope(); }
            if (method?.Name == "get_IsAvailable") return true;
            return method!.ReturnType == typeof(void) || !method.ReturnType.IsValueType ? null : Activator.CreateInstance(method.ReturnType);
        }
    }

    private sealed class FontScope : IDisposable { public void Dispose() => ImGui.PopFont(); }

    internal static void Run(string output, string? images)
    {
        Directory.CreateDirectory(output);
        var ctx = ImGui.CreateContext();
        var original = Icons.IconFont;
        var lang = Loc.Language;
        var photos = new List<nint>();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.LogFilename = null;
            io.DeltaTime = 1f/60;
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var assets = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher","dalamudAssets","dev","UIRes");
            var ranges = stackalloc ushort[] { 0x20,0xff,0x2000,0x22ff,0 };
            var icons = stackalloc ushort[] { 0xe000,0xf900,0 };
            io.FontDefault = io.Fonts.AddFontFromFileTTF(Path.Combine(fonts,"segoeui.ttf"),17,default,ranges);
            var theme = (Theme)RuntimeHelpers.GetUninitializedObject(typeof(Theme));
            IFontHandle Handle(float height)
            {
                var fake = DispatchProxy.Create<IFontHandle,FaceProxy>();
                ((FaceProxy)(object)fake).Face = io.Fonts.AddFontFromFileTTF(Path.Combine(fonts,"seguisb.ttf"),height,default,ranges);
                return fake;
            }
            Property(theme,"Title",Handle(30));
            Property(theme,"Heading",Handle(22));
            var iconFont = io.Fonts.AddFontFromFileTTF(Path.Combine(assets,"FontAwesomeFreeSolid.otf"),15,default,icons);
            Icons.IconFont = () => iconFont;
            byte* data;
            int tw, th;
            io.Fonts.GetTexDataAsRGBA32(0,&data,&tw,&th);
            var atlas = new List<nint>();
            for(int i=0; i<io.Fonts.Textures.Size; i++)
            {
                io.Fonts.GetTexDataAsRGBA32(i,&data,&tw,&th);
                UiRenderer.Dimensions[i]=(tw,th);
                atlas.Add((nint)data);
                io.Fonts.SetTexID(i,new ImTextureID((ulong)(i+1)));
            }
            int width = tw, height = th;
            var tiles = new List<TileImage>();
            if (images != null) foreach(var path in File.ReadAllLines(images))
            {
                using var image = new Bitmap(path);
                int w = image.Width, h = image.Height;
                var rgba = new byte[checked(w*h*4)];
                for(int y=0;y<h;y++) for(int x=0;x<w;x++)
                {
                    var c=image.GetPixel(x,y);
                    int n=(y*w+x)*4;
                    rgba[n]=c.R; rgba[n+1]=c.G; rgba[n+2]=c.B; rgba[n+3]=c.A;
                }
                nint ptr=Marshal.AllocHGlobal(rgba.Length);
                photos.Add(ptr);
                Marshal.Copy(rgba,0,ptr,rgba.Length);
                UiRenderer.Dimensions[atlas.Count]=(w,h);
                atlas.Add(ptr);
                tiles.Add(new(new ImTextureID((ulong)atlas.Count),w,h));
            }
            var buffers = atlas.ToArray();
            int rendered=0;
            foreach (var language in new[] {"en","de"})
            {
                Loc.SetLanguage(language);
                var items=Fixture.Items();
                if(images!=null)
                {
                    var paths=File.ReadAllLines(images);
                    for(int i=0;i<Math.Min(items.Length,paths.Length);i++)
                        items[i].Colors=PreviewPalette.Analyze(File.ReadAllBytes(paths[i]));
                    if(language=="en") Console.WriteLine("Palette sample "+string.Join(" | ",items.Select(g=>
                        string.Join("+",g.Colors.Select(c=>c.Name+c.Hex)))));
                }
                var desk=Fixture.Create(out var host,items);
                using var link=new StylistLink(desk);
                var ui=new StudioView(theme,desk,link,key =>
                {
                    int n=Array.FindIndex(items,g=>g.Key==key);
                    return n>=0 && n<tiles.Count ? tiles[n] : null;
                },()=>throw new InvalidOperationException(),()=>[])
                {
                    Shot=shot=>
                    {
                        var key=shot.Outfit.Pieces[0].Key;
                        int n=Array.FindIndex(items,g=>g.Key==key);
                        return n>=0 && n<tiles.Count ? tiles[n] : default(TileImage);
                    }
                };
                desk.Favorite(items[0]);
                desk.Favorite(items[5]);
                desk.Favorite(items[7]);
                desk.Sync([new(4,items[9].Key,items[9].Name,false),new(6,items[15].Key,items[15].Name,false)]);
                desk.ToggleLock(6);
                desk.Add(items[0]);
                desk.Add(items[1]);
                desk.Add(items[5]);
                var choices=Fixture.Choices(items);
                desk.SaveLook(choices[0]);
                desk.Notice=null;
                void Frame(int w=984,int h=796)
                {
                    io.DisplaySize=new(w+16,h+16);
                    ImGui.NewFrame();
                    theme.Push();
                    ImGui.SetNextWindowPos(new(8,8));
                    ImGui.SetNextWindowSize(new(w,h));
                    ImGui.Begin("Forma Closet###FormaClosetMain",ImGuiWindowFlags.NoCollapse|ImGuiWindowFlags.NoScrollbar|ImGuiWindowFlags.NoScrollWithMouse);
                    ui.Draw();
                    ImGui.End();
                    theme.Pop();
                    ImGui.Render();
                }
                int clickHeight=796;
                void Click(float x,float y,int button=0)
                {
                    io.AddMousePosEvent(x,y);
                    Frame(984,clickHeight);
                    io.AddMouseButtonEvent(button,true);
                    Frame(984,clickHeight);
                    io.AddMouseButtonEvent(button,false);
                    Frame(984,clickHeight);
                    io.AddMousePosEvent(-200,-200);
                    Frame(984,clickHeight);
                }
                void Snapshot(Section page,string name,int w=984,int h=796)
                {
                    if (ui.Page!=page) ui.Navigate(page);
                    for(int i=0; i<4;i++) Frame(w,h);
                    var render = ImGui.GetDrawData();
                    if(render.TotalVtxCount < 500) throw new InvalidOperationException("Empty UI");
                    UiRenderer.Save(render.Handle,buffers,width,height,Path.Combine(output,name+"-"+language+".png"));
                    rendered++;
                }
                Snapshot(Section.Wardrobe,"wardrobe");
                Click(392,196);
                Snapshot(Section.Wardrobe,"colors");
                Click(400,60);
                Click(100,300);
                LogicTests.Require(desk.Draft.Count==2,"Grid removes pick with click");
                Click(100,300);
                LogicTests.Require(desk.Draft.Count==3,"Grid adds pick with click");
                Click(100,300,1);
                Snapshot(Section.Wardrobe,"details");
                Click(89,157);
                Click(564,110);
                LogicTests.Require(ui.Page==Section.Stylist,"Stylist tab clickable");
                desk.ToggleLock(6);
                desk.LoadDraft([]);
                Snapshot(Section.Stylist,"ask");
                if (desk.Present(choices,Origin.Assistant) != null) throw new InvalidDataException();
                Snapshot(Section.Stylist,"stylist");
                Click(550,290);
                LogicTests.Require(desk.Selected==2 && !host.Trying,"Selecting C does not equip");
                Snapshot(Section.Stylist,"choice-c");
                Click(345,290);
                LogicTests.Require(desk.Selected==1 && !host.Trying,"Selecting B does not equip");
                Snapshot(Section.Studio,"compare");
                Snapshot(Section.Studio,"compare-small",720,540);
                Snapshot(Section.Stylist,"choice-b");
                Click(84,746);
                LogicTests.Require(host.Previews==1 && desk.Preview==choices[1],"Preview click uses selected look");
                Snapshot(Section.Stylist,"preview");
                host.PrioritiesByMod[items[0].Key.Mod]=new(true,1320);
                host.PrioritiesByMod[items[4].Key.Mod]=new(true,1580);
                host.Missing="other_visible";
                host.VisibleSources[1]=items[0].Key.Mod;
                Click(808,640);
                Snapshot(Section.Stylist,"priorities");
                LogicTests.Require(ui.HasPriorityWindow,"Open priority manager from the rail");
                Click(ui.PriorityOrigin.X+151,ui.PriorityOrigin.Y+507);
                LogicTests.Require(desk.PreviewSettings?.Priorities.GetValueOrDefault(items[8].Key.Mod)?.Mode=="auto" &&
                    host.Keeps==0 && host.Previews==2,"A priority edit refreshes the preview without a Keep");
                ui.ClosePriorities();
                host.PrioritiesByMod.Clear();
                host.Missing=null;
                host.VisibleSources.Clear();
                Frame();
                Click(884,745);
                LogicTests.Require(host.Keeps==0,"Confirm Keep is a separate action");
                Snapshot(Section.Stylist,"confirm");
                Click(300,95);
                Click(247,744);
                LogicTests.Require(!host.Trying && host.Puts==1 && host.Keeps==0,"Cancel and revert preview");
                Click(400,744);
                Snapshot(Section.Stylist,"save");
                Click(470,780);
                LogicTests.Require(desk.Preferences.Saved.Count==2 && desk.Preferences.Saved[0].Name==choices[1].Title &&
                    host.Keeps==0 && !host.Trying,"Save B without applying it");
                Snapshot(Section.Outfits,"outfits",760,590);
                host.Context=new(17,12,8,"roam","JOB","City","Rain");
                Click(136,200);
                Snapshot(Section.Outfits,"assignments");
                Click(136,200);
                Click(200,326);
                LogicTests.Require(ui.Page==Section.Stylist && desk.Source==Origin.Saved && desk.Selection?.Title==choices[1].Title,
                    "Review just-saved choice B");
                Click(84,746);
                Click(884,745);
                Click(661,715);
                LogicTests.Require(host.Keeps==1 && !host.Trying,"Confirmed keep on the reviewed outfit");
                Snapshot(Section.Outfits,"saved-list");
                Click(330,165);
                Snapshot(Section.Outfits,"history");
                Click(194,303);
                LogicTests.Require(ui.Page==Section.Stylist && desk.Source==Origin.History && !host.Trying,"History opens for review only");
                host.Groups=[new(){Group="Top Toggles",Multi=true,Choices=["Bow","Chains"],On=["Bow"]},
                    new(){Group="Design",Choices=["Plain","Lace"],On=["Plain"]}];
                Click(84,746);
                Click(800,262);
                Snapshot(Section.Wardrobe,"mod-options",984,1040);
                clickHeight=1040;
                Click(364,699);
                LogicTests.Require(desk.PreviewSettings?.Options.Values.Any(v=>v["Top Toggles"].SequenceEqual(["Bow","Chains"])) == true,
                    "Checkbox edits the preview");
                Snapshot(Section.Wardrobe,"toggle-on",984,1040);
                Click(38,704);
                LogicTests.Require(desk.PreviewSettings?.Options.Values.Any(v=>v["Top Toggles"].SequenceEqual(["Chains"])) == true,
                    "Changing another toggle preserves the first preview edit");
                Click(49,668);
                LogicTests.Require(desk.PreviewSettings?.Options.Count==0,"Reset returns to original toggles");
                Click(164,767);
                Snapshot(Section.Wardrobe,"mod-design",984,1040);
                Click(98,818);
                LogicTests.Require(desk.PreviewSettings?.Options.Values.Any(v=>v["Design"].Single()=="Lace")==true,"Choose a design from dropdown");
                host.Versions=[new(9283,"Best Man's Jacket",65770),new(10398,"Spotted Spencer",131306)];
                Click(166,699);
                Snapshot(Section.Wardrobe,"base-items",984,1040);
                Click(115,773);
                LogicTests.Require(desk.PreviewSettings?.BaseItems.Values.Contains(10398UL)==true,"Select alternate item");
                clickHeight=796;
                desk.Revert();
                ui.Navigate(Section.Settings);
                Frame(1008,842);
                Thread.Sleep(150);
                Snapshot(Section.Settings,"setup",1008,842);
                ui.OpenPriorities(1);
                Snapshot(Section.Settings,"priority-defaults");
                ui.OpenPriorities(2);
                host.Range=new(Guid.NewGuid(),"fixture",1000,1999,0,desk.Index,
                    [new("example","Angel Skirt","stable",1870,1000)],0,0);
                Snapshot(Section.Settings,"priority-normalize");
                Click(ui.PriorityOrigin.X+265,ui.PriorityOrigin.Y+181);
                LogicTests.Require(ui.ReviewingPriorities,"Review opens a plan without applying");
                Snapshot(Section.Settings,"priority-review");
                Snapshot(Section.Settings,"priority-small",720,540);
                LogicTests.Require(ui.PriorityWindowFits && ui.ReviewingPriorities,"The review remains in view after resizing");
                ui.ClosePriorities();
                host.Range=null;
                Snapshot(Section.Wardrobe,"small",720,540);

                // Render a paired Studio with no connected chat. Use the same
                // local fixture images as the wardrobe in place of game captures.
                host.Forma=new FormaBridge(new SharedAssistantTests().Peer);
                host.Groups=[];
                host.Versions=[];
                LogicTests.Require(desk.Present(choices,Origin.Saved)==null,"Restore comparison board");
                foreach (var choice in choices)
                {
                    desk.Select(Array.IndexOf(choices,choice));
                    LogicTests.Require(desk.Try(choice)==null,"Start local comparison");
                    LogicTests.Require(desk.ChooseShape(choice,host.Forma.Catalog().Single())==null,"Pair local shape");
                    link.PinStudioView(desk.PreviewSettings!,"left");
                    for(int i=0;i<8 && link.Capturing;i++)
                    {
                        link.Update();
                        if (link.Capturing) Thread.Sleep(26);
                    }
                    LogicTests.Require(link.StudioError==null && !link.Capturing,"Finish local comparison");
                }
                LogicTests.Require(!link.Listening && link.StudioViews.Count==3,"Pin three try-ons without chat");
                Snapshot(Section.Studio,"paired",984,1040);
                Snapshot(Section.Studio,"paired-small",720,540);
                link.ClearStudioViews();
                desk.Revert();
                var many=items.Take(15).Select(g=>new Ensemble(g.Name,"",[Fixture.Pick(g)])).ToArray();
                LogicTests.Require(desk.Present(many,Origin.Local)==null,"Show all fifteen");
                desk.Select(14);
                Snapshot(Section.Stylist,"fifteen");
                Snapshot(Section.Studio,"last-page",720,540);
                LogicTests.Require(desk.Try(desk.Selection!)==null && desk.Preview==many[14],"Try on card O");
                desk.Select(1);
                LogicTests.Require(desk.Preview==many[14] && desk.Board.Length==15,"Navigation leaves the preview intact");
                desk.Revert();
            }
            Console.WriteLine($"PASS {rendered} ImGui renders with base item, option, outfit and paired Studio checks in EN and DE");
        }
        finally
        {
            Icons.IconFont=original;
            Loc.SetLanguage(lang);
            ImGui.DestroyContext(ctx);
            foreach(var ptr in photos) Marshal.FreeHGlobal(ptr);
        }
    }
}
