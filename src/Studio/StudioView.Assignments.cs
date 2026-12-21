using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private Guid _ruleLook;
    private bool _bindJob=true,_bindZone,_bindWeather;
    private string _activity="";
    private DressContext _suggestionContext;
    private long _contextRevision;
    private (OutfitRule Rule,SavedOutfit Outfit)[] _matches=[];

    private bool HasSuggestion()
    {
        if(!Prefs.SuggestRules || Prefs.Rules.Count==0 || !Room.Ready || Room.Problem!="")return false;
        if(_suggestionContext!=Room.Context || _contextRevision!=_desk.Revision)
        {
            _suggestionContext=Room.Context;
            _contextRevision=_desk.Revision;
            _matches=_desk.Suggestions().Take(3).ToArray();
        }
        return _matches.Length>0;
    }

    private static string Activity(string? id)=>id switch
    {
        "swim"=>T("Swimming","Schwimmen"),
        "fish"=>T("Fishing","Angeln"),
        "craft"=>T("Crafting","Handwerk"),
        "gather"=>T("Gathering","Sammeln"),
        "perform"=>T("Performing","Musizieren"),
        "ride"=>T("Riding","Reiten"),
        "roam"=>T("Exploring","Erkunden"),
        _=>T("Any activity","Alle Aktivitäten")
    };

    private void AssignmentPanel()
    {
        if(HasSuggestion())
        {
            foreach(var (rule,outfit) in _matches)
            {
                ImGui.PushID("suggest"+outfit.Id);
                Label(T("For right now · ","Für jetzt · ")+outfit.Name,Accent);
                if(ActionButton("tryRule",T("Try on","Anprobieren"),Fa.Eye,0,true,!Room.Busy && !_desk.HasPreview))
                    _desk.TrySuggestion(rule);
                ImGui.SameLine();
                Label(Short(rule.Label,Math.Max(65*S,Width-8*S)),Muted);
                ImGui.PopID();
            }
        }
        if(!ImGui.CollapsingHeader(T("Dynamic outfits","Dynamische Outfits")+" · "+Prefs.Rules.Count))return;
        Wrap(T("Match all selected conditions. A dot on Outfits shows a match. Only Try on changes your preview.",
            "Alle gewählten Bedingungen müssen passen. Ein Punkt zeigt Treffer an. Erst Anprobieren ändert die Vorschau."),Muted);
        bool enabled=Prefs.SuggestRules;
        if(ImGui.Checkbox(T("Suggest matching outfits","Passende Outfits vorschlagen"),ref enabled))
        { Prefs.SuggestRules=enabled; _desk.Changed(true); }
        var context=Room.Context;
        if(context.Ready && Prefs.Saved.Count>0)
        {
            var target=Prefs.Saved.Find(s=>s.Id==_ruleLook)??Prefs.Saved[0];
            ImGui.SetNextItemWidth(-1);
            if(ImGui.BeginCombo("##ruleTarget",target.Name))
            {
                foreach(var look in Prefs.Saved)
                    if(ImGui.Selectable(look.Name+"##bind"+look.Id,look==target))_ruleLook=(target=look).Id;
                ImGui.EndCombo();
            }
            string job=context.JobName is {Length:>0} ? context.JobName : "Job "+context.Job;
            string zone=context.Location is {Length:>0} ? context.Location : T("Zone ","Gebiet ")+context.Zone;
            string sky=context.Sky is {Length:>0} ? context.Sky : T("Weather ","Wetter ")+context.Weather;
            ImGui.Checkbox(job+"##bindJob",ref _bindJob);
            ImGui.Checkbox(zone+"##bindZone",ref _bindZone);
            if(context.Weather!=0)ImGui.Checkbox(sky+"##bindSky",ref _bindWeather);
            else _bindWeather=false;
            ImGui.SetNextItemWidth(-1);
            if(ImGui.BeginCombo("##bindActivity",Activity(_activity)))
            {
                foreach(var activity in new[]{"","roam","ride","swim","fish","craft","gather","perform"})
                    if(ImGui.Selectable(Activity(activity)+(context.Activity==activity?"  •":""),_activity==activity))_activity=activity;
                ImGui.EndCombo();
            }
            var parts=new List<string>();
            if(_bindJob)parts.Add(job);
            if(_bindZone)parts.Add(zone);
            if(_bindWeather)parts.Add(sky);
            if(_activity!="")parts.Add(Activity(_activity));
            var rule=new OutfitRule(target.Id,_bindJob?context.Job:0,_bindZone?context.Zone:0,
                _bindWeather?context.Weather:(byte)0,_activity,Words.Plain(string.Join(" · ",parts),192));
            if(ActionButton("assign",T("Add assignment","Zuordnung hinzufügen"),Fa.Plus,0,true,parts.Count>0 && Prefs.Rules.Count<100)
                && !_desk.AddRule(target,rule)) _desk.Notice=T("Assignment already exists.","Zuordnung bereits vorhanden.");
        }
        else Wrap(T("Save an outfit and wait until your character is ready.","Speichere ein Outfit und warte, bis deine Figur bereit ist."),Faint);
        for(int i=0;i<Prefs.Rules.Count;i++)
        {
            var rule=Prefs.Rules[i];
            if(ImGui.SmallButton(T("Remove","Entfernen")+"##rule"+i))
            { Prefs.Rules.RemoveAt(i); _desk.Changed(true); break; }
            ImGui.SameLine();
            Wrap((Prefs.Saved.Find(x=>x.Id==rule.Outfit)?.Name??"—")+" · "+rule.Label,rule.Matches(context)?Accent:Muted);
        }
        Divider();
    }
}
