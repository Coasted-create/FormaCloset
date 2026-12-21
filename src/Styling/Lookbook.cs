using System.Text.Json;
using FormaCloset.Connection;

namespace FormaCloset.Styling;

// Deliberately separate from configuration, story history, share codes and MCP.
// A stable GUID is the only file name. Only an explicit local button writes images.
internal sealed class Lookbook(string folder)
{
    internal sealed record Frame(string Angle,byte[] Jpeg);
    internal sealed record Page(int Version,Guid Outfit,DateTime Created,Frame[] Views);
    internal static bool Angle(string? name)=>name is "front" or "frontleft" or "left" or "right" or "back" or "current";
    private static bool Valid(Frame? frame)=>frame!=null && Angle(frame.Angle) &&
        frame.Jpeg is [255,216,255,..,255,217] && frame.Jpeg.Length<=180000;
    private string FileOf(Guid id)=>Path.Combine(folder,id.ToString("N")+".json");
    internal bool Add(SavedOutfit saved,IReadOnlyList<StudioShot> pins)
    {
        if(saved.Id==Guid.Empty || Ensemble.Restore(saved) is not { } target)return false;
        var views=pins.Where(p=>p.Outfit.SameSetup(target)).Select(p=>new Frame(p.Angle,p.Jpeg)).ToArray();
        if(views.Length is <1 or >3 || !views.All(Valid))return false;
        var path=FileOf(saved.Id);
        var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new Page(1,saved.Id,DateTime.UtcNow,views));
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                output.Write(bytes);
            File.Move(temporary,path,true);
            return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){return false;}
        finally
        {
            try{File.Delete(temporary);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
    }

    internal StudioShot[] Read(SavedOutfit saved)
    {
        if(saved.Id==Guid.Empty || Ensemble.Restore(saved) is not { } target)return [];
        try
        {
            using var input=new FileStream(FileOf(saved.Id),FileMode.Open,FileAccess.Read,FileShare.Read);
            if(input.Length is <10 or >750000)return [];
            var page=JsonSerializer.Deserialize<Page>(input);
            if(page is not {Version:1,Views.Length:>=1 and <=3} || page.Outfit!=saved.Id || !page.Views.All(Valid))return [];
            return page.Views.Select(f=>new StudioShot(target,f.Angle,f.Jpeg)).ToArray();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or FormatException){return [];}
    }

    internal bool Remove(Guid id)
    {
        if(id==Guid.Empty)return false;
        try{File.Delete(FileOf(id));return true;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
    }
}
