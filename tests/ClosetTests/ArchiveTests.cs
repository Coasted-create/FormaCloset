using FormaCloset.Game;
using FormaCloset.Styling;
using Lumina.Excel.Sheets;
using static LogicTests;

internal static class ArchiveTests
{
    internal static void Run(string root)
    {
        using var game=new Lumina.GameData(root,new Lumina.LuminaOptions
        {
            CacheFileResources=false, LoadMultithreaded=false, DefaultExcelLanguage=Lumina.Data.Language.English
        });
        var dyes=ItemIndex.ReadDyes(game.GetExcelSheet<Stain>() ?? throw new InvalidDataException("Missing stain sheet."));
        Require(dyes.Length>80 && dyes.Select(d=>d.Id).Distinct().Count()==dyes.Length &&
            dyes.All(d=>d.Id>0 && d.Name.Length>0),"Archive stain names and IDs");
        var red=dyes.First(d=>d.Name.Contains("Dalamud Red",StringComparison.OrdinalIgnoreCase));
        var blue=dyes.First(d=>d.Name.Contains("Royal Blue",StringComparison.OrdinalIgnoreCase));
        Console.WriteLine($"Game dyes {dyes.Length}, sample red {red.Hex}, blue {blue.Hex}");
        Require((red.Rgb>>16)>(red.Rgb&255) && (blue.Rgb>>16)<(blue.Rgb&255),"Correct RGB channel order");
        foreach (var theme in DyeDesigner.Themes)
        {
            var plan=DyeDesigner.Match(dyes,theme)!;
            Require(dyes.Contains(plan.Main) && dyes.Contains(plan.Detail) && dyes.Contains(plan.Accent),"Real stain palette");
        }
        var sheet=game.GetExcelSheet<Item>() ?? throw new InvalidDataException("Missing item sheet.");
        var jacket=sheet.GetRow(9283);
        var spencer=sheet.GetRow(10398);
        Require(jacket.ModelMain!=spencer.ModelMain && (jacket.ModelMain&65535)==234 && (spencer.ModelMain&65535)==234,
            "Same model set with distinct base variants");
        var wear=sheet.Where(item=>item.EquipSlotCategory.RowId!=0).Select(item=>ItemIndex.Restrictions(item)).ToArray();
        int multi=wear.Count(r=>r.Blocked!=0), dual=wear.Count(r=>r.Channels==2);
        Require(multi>0 && dual>0 && wear.All(r=>r.Channels is >=0 and <=2 && (r.Blocked & ~1023)==0),
            "Real equipment block flags and dye channels");
        Console.WriteLine($"PASS archive dyes, {DyeDesigner.Themes.Length} palettes, {wear.Length} items with equip slots, {dual} dual-channel, {multi} restrictions");
    }
}
