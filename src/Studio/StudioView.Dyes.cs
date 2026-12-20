using System.Numerics;
using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private int _palette;
    private string DyeLabel(byte id) => id == 0 ? T("No dye","Keine Farbe")
        : Room.Dyes.FirstOrDefault(d => d.Id == id)?.Name ?? "#" + id;

    private void OutfitDyes(Ensemble outfit)
    {
        if (!ImGui.CollapsingHeader(T("Dye designer","Farbgestaltung"))) return;
        var theme = DyeDesigner.Themes[_palette];
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##palette",theme.Title))
        {
            for (int i=0; i<DyeDesigner.Themes.Length; ++i)
                if (ImGui.Selectable(DyeDesigner.Themes[i].Title, i == _palette)) theme = DyeDesigner.Themes[_palette = i];
            ImGui.EndCombo();
        }
        if (DyeDesigner.Match(Room.Dyes,theme) is not { } plan)
        {
            Wrap(T("Waiting for the game dye list.","Warte auf die Farbliste des Spiels."), Faint);
            return;
        }
        foreach (var dye in new[] { plan.Main, plan.Accent, plan.Detail })
        {
            DyeDot(dye);
            Label(Short(dye.Name + " · " + dye.Hex, Width - 8*S), Muted);
        }
        var changes = plan.For(_desk,outfit);
        Wrap(T("Uses the base item’s dye channels. Mod materials may look different.",
            "Nutzt die Farbkanäle der Basisgegenstände. Mod-Materialien können anders aussehen."),Faint);
        ImGui.BeginDisabled(!_desk.CanKeep || changes.Count == 0);
        if (ImGui.SmallButton(T("Try palette","Palette anprobieren"))) _desk.ApplyPalette(changes);
        ImGui.EndDisabled();
        if (outfit.Dyes.Count != 0)
        {
            ImGui.SameLine();
            ImGui.BeginDisabled(!_desk.CanKeep);
            if (ImGui.SmallButton(T("Reset dyes","Farben zurücksetzen")))
                _desk.ApplyPalette(outfit.Dyes.Keys.ToDictionary(k=>k,_=>default(DyePair)));
            ImGui.EndDisabled();
        }
        foreach (var p in outfit.Pieces.OrderBy(p=>p.Slot)) PieceDyes(outfit,p);
    }

    private static void DyeDot(GameDye dye)
    {
        var at = ImGui.GetCursorScreenPos() + new Vector2(9*S,ImGui.GetTextLineHeight()*.5f);
        var draw = ImGui.GetWindowDrawList();
        draw.AddCircleFilled(at,7*S,U32(Rgb(dye.Rgb)));
        draw.AddCircle(at,7*S,U32(dye.Metallic ? Gold : Line));
        ImGui.Dummy(new(18*S,ImGui.GetTextLineHeight()));
        ImGui.SameLine();
    }

    private void PieceDyes(Ensemble outfit, Pick pick)
    {
        var count = _desk.RulesFor(outfit,pick).Channels;
        if (count < 1) return;
        var pair = outfit.Dyes.GetValueOrDefault(pick.Slot);
        ImGui.PushID("stains" + pick.Slot);
        Label(Slots.Label(pick.Slot) + " · " + T("Dyes","Farben"), Accent);
        ImGui.BeginDisabled(!_desk.CanKeep);
        for (int c=0; c<count; c++)
        {
            byte current = c==0 ? pair.First : pair.Second;
            byte? next = null;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##stain"+c,(c+1)+"  ·  "+DyeLabel(current)))
            {
                if (ImGui.Selectable(DyeLabel(0), current == 0)) next = 0;
                foreach (var dye in Room.Dyes)
                {
                    DyeDot(dye);
                    if (ImGui.Selectable(dye.Name + "##" + dye.Id, dye.Id == current)) next = dye.Id;
                }
                ImGui.EndCombo();
            }
            if (next is { } id && id != current)
                _desk.ApplyPalette(new Dictionary<int,DyePair> { [pick.Slot] = c==0 ? new(id,pair.Second) : new(pair.First,id) });
        }
        ImGui.EndDisabled();
        ImGui.PopID();
    }
}
