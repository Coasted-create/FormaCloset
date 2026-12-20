using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private string _saveCollection="", _collection="", _findLook="";
    private string _editName="", _editNote="", _editFolder="";
    private SavedOutfit? _replaceLook, _editCollection;
    private readonly List<SavedOutfit> _compare = [];

    private void SaveCollectionFields()
    {
        ImGui.SetNextItemWidth(310*S);
        ImGui.InputTextWithHint("##saveFolder",T("Collection (optional)","Sammlung (optional)"),ref _saveCollection,48);
        if (Prefs.Saved.Count==0 || _saveCandidate==null) return;
        ImGui.SetNextItemWidth(310*S);
        if (ImGui.BeginCombo("##replace",_replaceLook?.Name ?? T("Save as new","Neu speichern")))
        {
            if (ImGui.Selectable(T("Save as new","Neu speichern"),_replaceLook==null)) _replaceLook=null;
            int id=0;
            foreach (var look in Prefs.Saved)
            {
                if (ImGui.Selectable(T("Replace · ","Ersetzen · ")+look.Name+"##look"+id++,ReferenceEquals(look,_replaceLook)))
                    _replaceLook=look;
            }
            ImGui.EndCombo();
        }
        if (_replaceLook==null) return;
        Label(T("Replace saved outfit","Gespeichertes Outfit ersetzen")+" · "+_replaceLook.Name,Warn);
        if (ImGui.Button(T("Confirm replacement","Ersetzen bestätigen")) && !string.IsNullOrWhiteSpace(_saveName) &&
            _desk.SaveLook(_saveCandidate with {Title=_saveName, Collection=_saveCollection},_replaceLook))
        {
            _saveCandidate=null;
            _replaceLook=null;
            ImGui.CloseCurrentPopup();
        }
    }

    private bool CollectionMatch(SavedOutfit look) =>
        (_collection=="" || _collection==look.Collection) &&
        (_findLook=="" || string.Join(" ",look.Name,look.Note,look.Collection).Contains(_findLook,StringComparison.OrdinalIgnoreCase));

    private void FilterCollections()
    {
        _compare.RemoveAll(l=>!Prefs.Saved.Contains(l));
        var folders=Prefs.Saved.Select(l=>l.Collection).Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct().Order().ToArray();
        if (!folders.Contains(_collection)) _collection="";
        float width=Width;
        ImGui.SetNextItemWidth(width*.52f);
        ImGui.InputTextWithHint("##findOutfits",T("Search saved outfits","Outfits suchen"),ref _findLook,60);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        var all=T("All collections","Alle Sammlungen");
        if (ImGui.BeginCombo("##collection",_collection==""?all:_collection))
        {
            if (ImGui.Selectable(all,_collection=="")) _collection="";
            foreach (var folder in folders)
                if (ImGui.Selectable(folder,_collection==folder)) _collection=folder;
            ImGui.EndCombo();
        }
        if (_compare.Count==0) return;
        if (ActionButton("comparePicked",T("Compare","Vergleichen")+" · "+_compare.Count,Fa.Images,0,true))
        {
            var looks=_compare.Select(Ensemble.Restore).OfType<Ensemble>().ToArray();
            if (looks.Length==_compare.Count && _desk.Present(looks,Origin.Saved)==null) Navigate(Section.Studio);
        }
        ImGui.SameLine();
        if (ImGui.SmallButton(T("Clear selection","Auswahl leeren"))) _compare.Clear();
    }

    private void CollectionButtons(SavedOutfit stored,Ensemble look)
    {
        bool on=_compare.Contains(stored);
        bool enabled=on || _compare.Count<3 && look.Pieces.Length==stored.Pieces.Count;
        if (Button("",new(32*S,ImGui.GetFrameHeight()+4*S),on?Kind.Primary:Kind.Ghost,Fa.Images,enabled,"##compareRow"))
        {
            if (on) _compare.Remove(stored);
            else _compare.Add(stored);
        }
        Hint(T("Compare up to three complete looks in Studio.","Bis zu drei vollständige Outfits im Studio vergleichen."));
        ImGui.SameLine();
        if (Button("",new(32*S,ImGui.GetFrameHeight()+4*S),Kind.Ghost,Fa.Pen,true,"##editRow"))
        {
            _editCollection = ReferenceEquals(_editCollection,stored) ? null : stored;
            _editName=stored.Name;
            _editNote=stored.Note ?? "";
            _editFolder=stored.Collection ?? "";
        }
        Hint(T("Edit name, notes or collection","Name, Notiz oder Sammlung bearbeiten"));
        ImGui.SameLine();
    }

    private void EditCollection(SavedOutfit stored)
    {
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##editName",T("Name","Name"),ref _editName,60);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##editNote",T("Notes","Notiz"),ref _editNote,280);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##editFolder",T("Collection","Sammlung"),ref _editFolder,48);
        if (ImGui.SmallButton(T("Save details","Details speichern")) && !string.IsNullOrWhiteSpace(_editName))
        {
            stored.Name=Words.Plain(_editName,60);
            stored.Note=Words.Plain(_editNote,280);
            stored.Collection=Words.Plain(_editFolder,48);
            _desk.Changed(true);
            _editCollection=null;
        }
        ImGui.SameLine();
        if (ImGui.SmallButton(T("Cancel","Abbrechen"))) _editCollection=null;
    }
}
