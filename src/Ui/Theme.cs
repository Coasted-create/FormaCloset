// Modified for Forma Closet from Mod Closet 2 by Coasted-create and contributors (Apache-2.0).
using FormaCloset.Ui.Canvas;

namespace FormaCloset.Ui;

/// <summary> The closet's colours and type, from docs/DESIGN.md. Sizes elsewhere are mockup pixels times U. </summary>
public static class Theme
{
    // ---- colours ----
    public static readonly Colr Window     = Colr.Hex(0x10141C);
    public static readonly Colr Rail       = Colr.Hex(0x151D27);
    public static readonly Colr Line       = Colr.Hex(0x293949);
    public static readonly Colr Card       = Colr.Hex(0x1C2733);
    public static readonly Colr Raised     = Colr.Hex(0x253342);
    public static readonly Colr Picked     = Colr.Hex(0x214146);
    public static readonly Colr Edge       = Colr.Hex(0x344659);
    public static readonly Colr EdgeStrong = Colr.Hex(0x43576D);
    public static readonly Colr Text       = Colr.Hex(0xF0F6FA);
    public static readonly Colr Muted      = Colr.Hex(0xB1BFCC);
    public static readonly Colr Faint      = Colr.Hex(0x879BAE);
    public static readonly Colr Accent     = Colr.Hex(0x60DCCC);
    public static readonly Colr Gold       = Colr.Hex(0xF1C887);
    public static readonly Colr Good       = Colr.Hex(0x92DDB6);
    public static readonly Colr OnAccent   = Colr.Hex(0x0E1920);

    /// <summary> The option chips' fill on the "Wearing" strip (mockup #263648). </summary>
    public static readonly Colr Chip = Colr.Hex(0x263648);

    /// <summary> Slim face: the shelf icon buttons (mockup #182531). </summary>
    public static readonly Colr IconTile = Colr.Hex(0x182531);

    /// <summary> Move: the shelf under the pointer, and the place a lifted card left (mockup #204847, #121C27). </summary>
    public static readonly Colr DropFill = Colr.Hex(0x204847);
    public static readonly Colr GoneFill = Colr.Hex(0x121C27);

    /// <summary> "Lightens slightly" under the mouse: white at a few percent. </summary>
    public static readonly Colr HoverWash = Colr.Hex(0xFFFFFF, 0.06f);

    /// <summary> Marks on a picture ("6 versions"): dark see-through. </summary>
    public static readonly Colr NoteFill = Colr.Hex(0x0E1920, 0.82f);

    /// <summary> The placeholder icon on a picture tile. </summary>
    public static readonly Colr TileIcon = Colr.Hex(0xF0F6FA, 0.28f);

    /// <summary> Picture placeholders, cycled by a stable hash of the thing shown. </summary>
    public static readonly Colr[] Tints =
    {
        Colr.Hex(0x23394C), Colr.Hex(0x293747), Colr.Hex(0x274041), Colr.Hex(0x243840), Colr.Hex(0x343E41), Colr.Hex(0x293746),
    };

    /// <summary> A tint that stays the same for the same text, whatever order things come in. </summary>
    public static Colr Tint(string key)
    {
        var h = 2166136261u;
        foreach (var ch in key)
            h = (h ^ ch) * 16777619u;
        return Tints[(int)(h % (uint)Tints.Length)];
    }

    // ---- type (sizes in mockup pixels) ----
    public static readonly TextStyle Body       = new(FontFace.Body, 14);
    public static readonly TextStyle BodyMedium = new(FontFace.Body, 14, Weight.Medium);
    public static readonly TextStyle BodyBold   = new(FontFace.Body, 14, Weight.Bold);
    public static readonly TextStyle Strong     = new(FontFace.Body, 15, Weight.Bold);
    public static readonly TextStyle Caption    = new(FontFace.Body, 13);
    public static readonly TextStyle Small      = new(FontFace.Body, 12);
    public static readonly TextStyle SmallBold  = new(FontFace.Body, 12, Weight.Bold);
    public static readonly TextStyle Label      = new(FontFace.Body, 11, Weight.Regular, 0.08f, true);
    public static readonly TextStyle Mark       = new(FontFace.Body, 11, Weight.Bold);
    public static readonly TextStyle MarkPlain  = new(FontFace.Body, 11);
    public static readonly TextStyle Title      = new(FontFace.Display, 26, Weight.Bold, 0.05f, true);
    public static readonly TextStyle Heading    = new(FontFace.Display, 34, Weight.Bold, 0.02f);
    public static readonly TextStyle SlimHeading = new(FontFace.Display, 28, Weight.Bold, 0.02f);
}
