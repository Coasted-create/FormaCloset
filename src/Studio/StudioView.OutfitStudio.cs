using System.Numerics;
using Dalamud.Bindings.ImGui;
using FormaCloset.Connection;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private int _compareSlot = -1;
    private bool _single;
    private float _studioScale = 1;
    internal Func<StudioShot,TileImage?>? Shot { get; init; }
    internal Action? OpenForma { get; init; }
    private void FormaSetupButton()
    {
        if (OpenForma!=null && ImGui.SmallButton(T("Open Forma setup","Forma-Einrichtung öffnen")))
            OpenForma();
    }
    private string _viewAngle="current";
    private static string ViewName(string angle) => angle switch
    {
        "front"=>T("Front","Vorne"), "frontleft"=>"¾", "left"=>T("Left","Links"),
        "right"=>T("Right","Rechts"), "back"=>T("Back","Hinten"),
        _=>T("Current camera","Aktuelle Kamera")
    };

    private void CompareShots()
    {
        var access=_link.Forma;
        if (!access.Available && _link.StudioViews.Count==0) return;
        if (!ImGui.CollapsingHeader(T("Compare try-ons","Anproben vergleichen"),ImGuiTreeNodeFlags.DefaultOpen)) return;
        if (!access.Views)
        {
            Wrap(T("Enable body views in Forma’s live editor for in-memory outfit comparisons.",
                "Für lokale Vergleiche aktiviere Körperansichten im Live-Editor von Forma."),Faint);
            return;
        }
        if (!access.Angles) _viewAngle="current";
        ImGui.SetNextItemWidth(Math.Min(158*S,Width*.31f));
        if (ImGui.BeginCombo("##studioAngle",ViewName(_viewAngle)))
        {
            foreach (var angle in new[]{"current","front","frontleft","left","right","back"})
            {
                if (!access.Angles && angle!="current") continue;
                if (ImGui.Selectable(ViewName(angle),_viewAngle==angle)) _viewAngle=angle;
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        var active=_desk.PreviewSettings;
        if (ActionButton("pinLook",_link.Capturing ? T("Capturing…","Aufnahme…") : T("Pin try-on","Anprobe anheften"),
            Fa.Camera,0,true,_desk.CanKeep && active!=null && !_link.Capturing)) _link.PinStudioView(active!,_viewAngle);
        Hint(T("Captures the equipped outfit, including nearby scene details. Only Save to lookbook stores it on disk. No upload.",
            "Nimmt das getragene Outfit samt Umgebung auf. Nur Ins Fotobuch speichert es lokal. Kein Upload."));
        if(access.Angles && active!=null && !_link.Capturing &&
            ActionButton("threeAngles",T("Inspect front, side and back","Vorne, seitlich und hinten prüfen"),Fa.Camera,0,false,_desk.CanKeep))
            _link.InspectAngles(active);
        if(access.Angles && active!=null)
            Hint(T("Replaces the current pins. Captures three angles and restores the camera after each one.",
                "Ersetzt die angehefteten Bilder. Nimmt drei Blickwinkel auf und stellt die Kamera jeweils zurück."));
        var views=_link.StudioViews;
        if (views.Count>0 || _link.Capturing)
        {
            var clear=T("Clear views","Bilder löschen");
            if (ImGui.GetItemRectMax().X+Spacing+ImGui.CalcTextSize(clear).X+ImGui.GetStyle().FramePadding.X*2 <
                ImGui.GetCursorScreenPos().X+Width) ImGui.SameLine();
            if (ImGui.SmallButton(clear)) _link.ClearStudioViews();
        }
        if (_link.StudioError!=null)
            Wrap(T("Capture unavailable. Wait for redraw, leave two seconds between views and check the framing in Forma.",
                "Aufnahme nicht verfügbar. Warte auf die Aktualisierung, lasse zwei Sekunden Abstand und prüfe den Bildausschnitt in Forma."),Warn);
        else if (active!=null)
            Label(T("Capture current try-on · ","Aktuelle Anprobe · ")+active.Title,Muted);
        else Wrap(T("Try a look on first. Pin up to three views locally. Closing the window clears them.",
            "Probiere zuerst ein Outfit an. Bis zu drei lokale Ansichten werden beim Schließen gelöscht."),Faint);
        DrawPhotos(views);
    }

    private void DrawPhotos(IReadOnlyList<StudioShot> views)
    {
        if (views.Count==0) return;
        var col=(Width-(views.Count-1)*Spacing)/views.Count;
        var box=new Vector2(col,Math.Clamp(col*1.6f*_studioScale,180*S,600*S));
        for (int i=0;i<views.Count;i++)
        {
            if (i>0) ImGui.SameLine();
            var snap=views[i];
            ImGui.BeginGroup();
            var p=ImGui.GetCursorScreenPos();
            var draw=ImGui.GetWindowDrawList();
            ImGui.Dummy(box);
            draw.AddRectFilled(p,p+box,U32(Panel),7*S);
            var texture=Shot?.Invoke(snap);
            if (texture is {Width:>0,Height:>0} img)
            {
                Vector2 size=new(img.Width,img.Height);
                size*=Math.Min(box.X/size.X,box.Y/size.Y);
                var pos=p+(box-size)/2;
                draw.AddImageRounded(img.Texture,pos,pos+size,Vector2.Zero,Vector2.One,uint.MaxValue,6*S);
            }
            else
            {
                string message = texture==null ? T("Waiting for image","Warte auf Bild") :
                    T("Image unavailable","Bild nicht verfügbar");
                draw.AddText(p+new Vector2(8*S),U32(texture==null ? Muted : Warn),Short(message,col-16*S));
            }
            ImGui.TextColored(Accent,Short(snap.Outfit.Title,col-5*S));
            Hint(snap.Outfit.Title);
            ImGui.TextColored(Muted,Short(ViewName(snap.Angle),col-5*S));
            ImGui.EndGroup();
        }
    }

    private LinkedShape[] _presets = [];
    private void ShapePicker(Ensemble outfit)
    {
        var forma = Room.Forma;
        var current = outfit.Shape;
        if (forma==null && current==null) return;
        var status = forma?.Status() ?? default;
        if (!status.Shapes && current==null)
        {
            if (status.Available)
            {
                Wrap(T("Allow wardrobe access in Forma to pair a saved shape.",
                    "Aktiviere den Garderobenzugriff in Forma, um eine Form zu verknüpfen."),Faint);
                FormaSetupButton();
            }
            return;
        }
        var none = T("Clothing only","Nur Kleidung");
        var caption = current==null ? none : current.Name+"  ·  v"+current.Revision;
        ImGui.SetNextItemWidth(Math.Min(360*S,Width-80*S));
        if (ImGui.BeginCombo("Forma##savedShape",Short(caption,Math.Min(310*S,Width-132*S))))
        {
            if (ImGui.IsWindowAppearing()) _presets = forma?.Catalog() ?? [];
            if (ImGui.Selectable(none,current==null)) _desk.ChooseShape(outfit,null);
            foreach (var shape in _presets)
                if (ImGui.Selectable(shape.Name+"  ·  v"+shape.Revision+"##"+shape.Id,current==shape))
                    _desk.ChooseShape(outfit,shape);
            if (_presets.Length==0) Wrap(T("Save a whole-character preset in Forma first.","Speichere zuerst eine komplette Form in Forma."),Faint);
            ImGui.EndCombo();
        }
        Hint(T("Pair this look with a specific saved shape revision. Changes to a running preview apply immediately.",
            "Verknüpfe eine feste Version der Form. In einer laufenden Vorschau werden Änderungen sofort sichtbar."));
        if (!status.Shapes && current!=null) Wrap(Explain("shapes_disabled"),Warn);
    }

    private void OutfitStudio()
    {
        StudioHeader();
        var looks = _desk.Board;
        if (looks.Length == 0 && Active() is { } draft) looks = [draft];
        if (looks.Length == 0)
        {
            CompareShots();
            _theme.HeadingText(T("Compare your looks","Outfits vergleichen"));
            Wrap(T("Build a draft, request ideas or select up to three saved looks with the images button in Outfits.",
                "Erstelle einen Entwurf, frage nach Ideen oder markiere bis zu drei gespeicherte Outfits über das Bilder-Symbol."));
            if (ActionButton("chooseSaved",T("My outfits","Meine Outfits"),Fa.Bookmark))
            { _shelfView=Origin.Saved; Navigate(Section.Outfits); }
            ImGui.SameLine();
            if (ActionButton("chooseIdeas","Stylist",Fa.WandMagicSparkles)) Navigate(Section.Stylist);
            return;
        }
        int start=SuggestionPage(looks.Length);
        var page=looks.Length<=3?looks:looks[start..Math.Min(looks.Length,start+3)];
        var index = Math.Clamp(_desk.Selected,0,looks.Length-1);
        var selected = looks[index];
        var effective = ReferenceEquals(selected,_desk.Preview) ? _desk.PreviewSettings! : selected;
        if(!ReferenceEquals(_angleLook,selected.Pieces))
        {
            _angleLook=selected.Pieces;
            _viewAngle=selected.Angle;
        }
        if (looks.Length>1)
        {
            var width = (Width-(page.Length-1)*Spacing)/page.Length;
            for (var i=start;i<start+page.Length;++i)
            {
                if (i>start) ImGui.SameLine();
                var text = $"{(char)('A'+i)}  ·  " + looks[i].Title;
                if (Button(Short(text,width-24*S),new(width,ImGui.GetFrameHeight()+5*S),i==index?Kind.Primary:Kind.Secondary,
                    Fa.None,true,"##chooseLook"+i)) _desk.Select(i);
                Hint(text);
            }
            ImGui.Checkbox(T("Enlarge selected look","Auswahl vergrößern"),ref _single);
            ImGui.SameLine();
        }
        ImGui.SetNextItemWidth(Math.Min(165*S,Width*.45f));
        if (_compareSlot!=-1 && !looks.Any(l=>l.Pieces.Any(p=>p.Slot==_compareSlot))) _compareSlot=-1;
        var all = T("All pieces","Alle Teile");
        if (ImGui.BeginCombo("##compareSlot",_compareSlot==-1?all:Slots.Label(_compareSlot)))
        {
            if (ImGui.Selectable(all,_compareSlot==-1)) _compareSlot=-1;
            foreach (var slot in looks.SelectMany(l=>l.Pieces).Select(p=>p.Slot).Distinct().Order())
                if (ImGui.Selectable(Slots.Label(slot),_compareSlot==slot)) _compareSlot=slot;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Min(150*S,Width-80*S));
        ImGui.SliderFloat(T("Zoom","Zoom"),ref _studioScale,.55f,1.8f,"%.2f ×",ImGuiSliderFlags.AlwaysClamp);
        Wrap(T("Garment previews show the source art. Try on to check the actual fit, options and dyes.",
            "Bilder zeigen das Ausgangsmodell. Prüfe Passform, Optionen und Farben durch Anprobieren."), Faint);
        RecipeShare(effective);
        ShapePicker(effective);
        FitEditor(effective);
        CompareShots();
        var shown = _single ? [selected] : page;
        var col = (Width - (shown.Length-1)*Spacing) / shown.Length;
        var order = new int[] {1,3,4,0,2,5,6,7,8,9};
        var artH = Math.Min(400*S,Math.Max(col*.86f,182*S))*_studioScale;
        foreach (var slot in order.Where(slot=>(_compareSlot<0 || _compareSlot==slot) && shown.Any(l=>l.Pieces.Any(p=>p.Slot==slot))))
        {
            ImGui.PushID(slot);
            Label(Slots.Label(slot), Accent);
            for (int i=0;i<shown.Length;++i)
            {
                if (i!=0) ImGui.SameLine();
                var look = shown[i];
                var pick = look.Pieces.FirstOrDefault(p=>p.Slot==slot);
                ImGui.BeginGroup();
                var at=ImGui.GetCursorScreenPos();
                ImGui.InvisibleButton("##photo"+i,new(col,artH));
                var part = look.Pieces.Contains(pick) ? Index.ByKey.GetValueOrDefault(pick.Key) : null;
                if (part != null)
                {
                    if (ImGui.IsItemVisible()) Artwork(pick.Key,at,at+new Vector2(col,artH),8*S);
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Left)) _desk.Select(_single ? index : start+i);
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                    { Navigate(Section.Wardrobe); _details=part.Id; _labels=part.Label(Prefs); }
                    Hint(part.Name + " · " + T("Right-click for options","Rechtsklick für Optionen"));
                }
                else ImGui.GetWindowDrawList().AddRectFilled(at,at+new Vector2(col,artH),U32(Panel),8*S);
                if (ReferenceEquals(look,selected))
                    ImGui.GetWindowDrawList().AddRect(at,at+new Vector2(col,artH),U32(Accent),8*S,0,1.5f*S);
                var caption = part?.Name ?? T("Unchanged","Unverändert");
                ImGui.TextColored(Text,Short(caption,col-8*S));
                var setting=ReferenceEquals(look,_desk.Preview)?_desk.PreviewSettings!:look;
                if (setting.Dyes.TryGetValue(slot,out var pair))
                    ImGui.TextColored(Muted,Short(DyeLabel(pair.First)+(pair.Second==0?"":" / "+DyeLabel(pair.Second)),col-8*S));
                else ImGui.Dummy(new(1,LineH));
                ImGui.EndGroup();
            }
            ImGui.PopID();
        }
        Divider();
        _theme.HeadingText(Short(effective.Title, Width-10*S));
        if (ActionButton("editOutfit",T("Edit this outfit","Outfit bearbeiten"),Fa.Pen))
            if (_desk.EditDraft(effective)==null) Navigate(Section.Wardrobe);
        Feedback(effective);
        CheckOutfit(effective);
        if (ReferenceEquals(selected,_desk.Preview)) OutfitDyes(effective);
    }
}
