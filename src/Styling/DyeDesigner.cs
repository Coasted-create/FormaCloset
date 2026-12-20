namespace FormaCloset.Styling;

internal sealed record DyeTheme(string Id, string English, string German, uint Primary, uint Accent, uint Detail)
{
    internal string Title => Loc.Language == "de" ? German : English;
}
internal sealed record DyePlan(DyeTheme Theme, GameDye Main, GameDye Accent, GameDye Detail)
{
    internal Dictionary<int,DyePair> For(OutfitDesk desk, Ensemble outfit)
    {
        var result = new Dictionary<int, DyePair>();
        foreach (var piece in outfit.Pieces)
        {
            var channels = desk.RulesFor(outfit, piece).Channels;
            if (channels <= 0) continue;
            var (one, two) = piece.Slot switch
            {
                1 => (Main, Accent),
                3 or 4 => (Detail, Main),
                _ => (Accent, Detail)
            };
            result.Add(piece.Slot, new(one.Id, channels > 1 ? two.Id : (byte)0));
        }
        return result;
    }
}

internal static class DyeDesigner
{
    internal static readonly DyeTheme[] Themes =
    [
        new("nocturne","Nocturne","Nachtmusik",0x1C2446,0xDED5BC,0x1D1921),
        new("rose","Rose & pearl","Rose und Perle",0xECBDCA,0xFFF9E6,0x964D62),
        new("cherry","Black cherry","Schwarzkirsche",0x8B102A,0xD6B87D,0x1A1718),
        new("jade","Jade silk","Jadeseide",0x246658,0xD5A561,0x172425),
        new("lilac","Lilac mist","Fliedernebel",0xA49AC7,0xF9EEE1,0x504463),
        new("ivory","Ivory & ink","Elfenbein und Tinte",0xF4EEE0,0xB49B68,0x232226)
    ];

    // Compuphase red-mean distance accounts for the higher sensitivity to green.
    private static double Distance(uint a, uint b)
    {
        int ar = (int)(a >> 16 & 255), br = (int)(b >> 16 & 255);
        var r = ar - br;
        var g = (int)(a >> 8 & 255) - (int)(b >> 8 & 255);
        var blue = (int)(a & 255) - (int)(b & 255);
        double mean = (ar + br) / 2.0;
        return (2 + mean / 256) * r * r + 4 * g * g + (2 + (255 - mean) / 256) * blue * blue;
    }
    internal static DyePlan? Match(IReadOnlyList<GameDye> catalog, DyeTheme theme)
    {
        if (catalog.Count == 0) return null;
        GameDye Nearest(uint target) => catalog.MinBy(d => Distance(target,d.Rgb))!;
        return new(theme,Nearest(theme.Primary),Nearest(theme.Accent),Nearest(theme.Detail));
    }
}
