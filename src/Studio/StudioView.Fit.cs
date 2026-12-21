using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private OutfitFit _fit;
    private Pick[]? _fitTarget;
    private OutfitFit _fitStart;
    private void FitEditor(Ensemble target)
    {
        var access=Room.Forma?.Status()??default;
        if(!access.Available && target.Fit==default)return;
        if(!ImGui.CollapsingHeader(T("Temporary outfit fit","Vorübergehende Passform")+(target.Fit!=default?"  •":"")))return;
        if(target.Pieces!=_fitTarget || target.Fit!=_fitStart)
        {
            _fitTarget=target.Pieces;
            _fitStart=_fit=target.Fit;
        }
        if(access.Fit)
        {
            Wrap(T("Small changes in hundredths of a Forma slider. Only this look uses them. Save to recall them later.",
                "Kleine Änderungen in Hundertsteln eines Forma-Reglers, nur für dieses Outfit. Speichere es zur späteren Nutzung."),Muted);
            int Adjust(string label,int value)
            {
                ImGui.SetNextItemWidth(Math.Min(224*S,Width*.58f));
                ImGui.SliderInt(label,ref value,-25,25,"%+d",ImGuiSliderFlags.AlwaysClamp);
                return value;
            }
            _fit=new(Adjust(T("Chest","Brust"),_fit.Chest),Adjust(T("Waist","Taille"),_fit.Waist),
                Adjust(T("Hips","Hüfte"),_fit.Hips),Adjust(T("Thighs","Oberschenkel"),_fit.Thighs),Adjust(T("Tail","Schweif"),_fit.Tail));
            if(ActionButton("fitApply",T("Apply to look","Auf Outfit anwenden"),Fa.Check,0,true,_fit!=target.Fit && !Room.Busy))
                _desk.SetFit(target,_fit);
            ImGui.SameLine();
        }
        else
        {
            Wrap(Explain("fit_disabled"),Faint);
            FormaSetupButton();
        }
        if(ActionButton("fitReset",T("Reset fit","Zurücksetzen"),Fa.Undo,0,false,!Room.Busy && (_fit!=default || target.Fit!=default)))
        {
            _fit=default;
            if(target.Fit!=default)_desk.SetFit(target,_fit);
        }
    }
}
