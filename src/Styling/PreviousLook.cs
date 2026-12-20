using FormaCloset.Core;
using FormaCloset.Looks;

namespace FormaCloset.Styling;

internal sealed record PreviousLook(string Name, PartKey[] Parts)
{
    internal static PreviousLook[] Read(string? path)
    {
        if (string.IsNullOrEmpty(path)) return [];
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is 0 or > 16_777_216 || info.LinkTarget != null) return [];
            var file = LooksFile.FromJson(File.ReadAllText(path), out var problem);
            if (!string.IsNullOrEmpty(problem)) return [];
            return file.Looks.OrderByDescending(l => l.Pinned).ThenByDescending(l => l.LastWornUtc).Take(250)
                .Select(l => new PreviousLook(Words.Plain(l.Name, 60), l.Pieces.Where(p => ClothingIndex.IsGear(p.Socket) &&
                          !Pieces.IsBodyPiece(p.Shelf)).Select(p => new PartKey(p.Mod, p.Socket)).Distinct().ToArray()))
                .Where(l => l.Parts.Length != 0).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { return []; }
    }

    internal (Ensemble Look, int Skipped) Resolve(ClothingIndex index, int locks)
    {
        var list = new List<Pick>();
        foreach (var key in Parts)
        {
            if (!index.ByKey.TryGetValue(key, out var item) || (item.PackageMask & locks) != 0 ||
                list.Any(p => index.ByKey[p.Key].Family == item.Family)) continue;
            var slot = index.FreeSlot(item, list);
            if (slot != -1) list.Add(new(key, slot));
        }
        return (new(Name != "" ? Name : list.Count == 0 ? "—" : index.ByKey[list[0].Key].Name, "", list.ToArray()), Parts.Length - list.Count);
    }
}
