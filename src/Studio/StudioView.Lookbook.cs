using Dalamud.Bindings.ImGui;
using FormaCloset.Connection;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    internal bool FullScreen { get; private set; }
    internal StudioShot[] PageShots { get; private set; }=[];
    private Pick[]? _angleLook;
    private SavedOutfit? _pageLook;
    private bool _photoConfirm;
    internal void CloseBook()
    {
        PageShots=[];
        _pageLook=null;
        _angleLook=null;
        _photoConfirm=false;
        FullScreen=false;
    }

    private void RecipeShare(Ensemble target)
    {
        if(!ImGui.SmallButton(T("Copy outfit recipe","Outfit-Rezept kopieren")))
        {
            Hint(T("Copies garment names, makers, equipment versions, dyes, toggles, fit and camera angle. No photos, shape or folders.",
                "Kopiert Teile, Ersteller, Versionen, Farben, Optionen, Passform und Blickwinkel. Keine Fotos, Form oder Ordner."));
            return;
        }
        if(OutfitRecipe.Share(target with {Angle=_viewAngle},Index) is { } code)
        {
            ImGui.SetClipboardText(code);
            _desk.Problem(null);
            _desk.Notice=T("Outfit code copied. Share a Forma character package separately.",
                "Outfit-Code kopiert. Ein Forma-Figurpaket kann separat geteilt werden.");
        }
        else _desk.Problem("invalid_recipe");
    }

    private void StudioHeader()
    {
        if(ActionButton("expandStudio",FullScreen?T("Window","Fenster"):T("Full screen","Vollbild"),Fa.Images,0,FullScreen))
            FullScreen=!FullScreen;
        ImGui.SameLine();
        if(ActionButton("pasteRecipe",T("Paste recipe","Rezept einfügen"),Fa.Copy,0,false,!_desk.HasPreview && !Room.Busy))
        {
            var pasted=OutfitRecipe.Resolve(ImGui.GetClipboardText(),_desk,out var error);
            if(pasted==null)_desk.Problem(error);
            else if(_desk.Present([pasted],Origin.Saved)==null)
                _desk.Notice=T("Review the imported look before trying it on.","Prüfe das importierte Outfit vor dem Anprobieren.");
        }
        if(_desk.Photos is not { } book || Prefs.Saved.Count==0)return;
        if(_pageLook!=null && !Prefs.Saved.Contains(_pageLook)){_pageLook=null;PageShots=[];}
        if(!ImGui.CollapsingHeader(T("Local lookbook","Lokales Fotobuch")))
        { PageShots=[];_pageLook=null;_photoConfirm=false;return; }
        Wrap(T("Save matching pins on this PC. Pictures can include nearby scenery. They stay out of chat and share codes.",
            "Passende Aufnahmen mit Umgebung lokal speichern. Bilder werden nicht in Chat oder Codes übernommen."),Muted);
        ImGui.SetNextItemWidth(-1);
        if(ImGui.BeginCombo("##lookbook",_pageLook?.Name??T("Select a saved outfit","Gespeichertes Outfit wählen")))
        {
            foreach(var stored in Prefs.Saved)
                if(ImGui.Selectable(stored.Name+"##photo"+stored.Id,stored==_pageLook))
                { _pageLook=stored;PageShots=book.Read(stored);_photoConfirm=false; }
            ImGui.EndCombo();
        }
        if(_pageLook==null || Ensemble.Restore(_pageLook) is not { } look)return;
        var pins=_link.StudioViews.Count(p=>p.Outfit.SameSetup(look));
        bool existing=PageShots.Length!=0;
        var saveLabel=existing?T("Replace photos","Bilder ersetzen"):T("Save to lookbook","Ins Fotobuch");
        if(ActionButton("archive",saveLabel+" · "+pins,Fa.Camera,0,true,pins>0 && !_link.Capturing))
        {
            if(book.Add(_pageLook,_link.StudioViews))
            {
                PageShots=book.Read(_pageLook);
                _photoConfirm=false;
                _desk.Changed(true);
            }
            else _desk.Problem("photo_storage");
        }
        if(existing)
        {
            ImGui.SameLine();
            if(ActionButton("forgetPhotos",_photoConfirm?T("Confirm delete","Löschen bestätigen"):T("Delete photos","Bilder löschen"),Fa.Trash))
            {
                if(!_photoConfirm)_photoConfirm=true;
                else if(book.Remove(_pageLook.Id)){PageShots=[];_photoConfirm=false;}
                else _desk.Problem("photo_storage");
            }
        }
        if(pins==0)Wrap(T("Try this exact saved look and pin a view to add photos.","Probiere dieses gespeicherte Outfit an und hefte eine Aufnahme an."),Faint);
        if(ImGui.SmallButton(T("Review in Studio","Im Studio ansehen")))_desk.Present([look],Origin.Saved);
        DrawPhotos(PageShots);
        Divider();
    }
}
