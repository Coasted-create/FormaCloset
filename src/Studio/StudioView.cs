using System.Numerics;
using Dalamud.Bindings.ImGui;
using FormaCloset.Core;
using FormaCloset.Connection;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal enum Section { Wardrobe, Outfits, Stylist, Studio, Settings }
internal readonly record struct TileImage(ImTextureID Texture, int Width, int Height);

/// <summary>Rendered by Dalamud and the native ImGui smoke test with the same draw code.</summary>
internal sealed partial class StudioView
{
    private readonly Theme _theme;
    private readonly OutfitDesk _desk;
    private readonly StylistLink _link;
    private readonly Func<PartKey, TileImage?> _picture;
    private readonly Action _openTools;
    private readonly Func<IReadOnlyList<PreviousLook>> _previous;
    private readonly SetupPanel _setup = new();
    private Section _section;
    private bool _saveOpen;
    private string _saveName = "";
    private Ensemble? _saveCandidate;
    private string _mixTerms = "";
    private string _details = "";
    private Ensemble? _confirmKeep;
    private SavedOutfit? _confirmDelete;
    private StylePreferences Prefs => _desk.Preferences;
    private ClothingIndex Index => _desk.Index;
    private IOutfitRoom Room => _desk.Room;
    internal Section Page => _section;
    internal static string T(string en, string de) => Loc.Language == "de" ? de : en;

    internal StudioView(Theme theme, OutfitDesk desk, StylistLink link, Func<PartKey, TileImage?> picture,
        Action openTools, Func<IReadOnlyList<PreviousLook>> previous)
    {
        _theme = theme;
        _desk = desk;
        _link = link;
        _picture = picture;
        _openTools = openTools;
        _previous = previous;
        _desk.BoardArrived = () =>
        {
            if (_desk.Source == Origin.Assistant && !_saveOpen && _details == "") Navigate(Section.Stylist);
            _confirmKeep = null;
        };
    }

    internal void Navigate(Section page)
    {
        if(page!=Section.Studio)CloseBook();
        _section = page;
        _details = "";
        _confirmDelete = null;
        if (page == Section.Stylist) _desk.OutputIsNew = false;
    }

    private static float Width => ImGui.GetContentRegionAvail().X;
    private static float Height => ImGui.GetContentRegionAvail().Y;
    private static float Spacing => ImGui.GetStyle().ItemSpacing.X;
    private static float LineH => ImGui.GetTextLineHeight();
    private static void Hint(string text)
    {
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(340 * S);
            ImGui.TextUnformatted(text);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
    }

    internal static string Short(string? name, float width)
    {
        if (string.IsNullOrEmpty(name) || width < 4 * S) return "";
        if (ImGui.CalcTextSize(name).X <= width) return name;
        int lo = 0, hi = name.Length;
        while (lo + 1 < hi)
        {
            var mid = (lo + hi) / 2;
            if (ImGui.CalcTextSize(name[..mid] + "…").X <= width) lo = mid;
            else hi = mid;
        }
        if (lo > 0 && char.IsHighSurrogate(name[lo - 1])) --lo;
        return name[..lo].TrimEnd() + "…";
    }

    private static void Label(string name, Vector4 color)
    {
        string text = Short(name, Width);
        ImGui.TextColored(color, text);
        if (text != name) Hint(name);
    }

    private static void Wrap(string text, Vector4? color = null) => Icons.Wrapped(color ?? Muted, text);
    private static bool ActionButton(string id, string label, Fa icon, float width = 0, bool primary = false, bool enabled = true) =>
        Button(label, new(width, ImGui.GetFrameHeight() + 4 * S), primary ? Kind.Primary : Kind.Secondary, icon, enabled, "##" + id);

    internal void Draw()
    {
        var accent = Rgb((uint)Prefs.Accent);
        SetAccent(new(accent.X, accent.Y, accent.Z));
        var s = S;
        var top = ImGui.GetCursorScreenPos();
        var available = Width;
        var draw = ImGui.GetWindowDrawList();
        var rowHeight = ImGui.GetFrameHeight() + 4 * s;
        var center = top.Y + rowHeight / 2;
        draw.AddCircleFilled(new(top.X + 5*s, center), 4.2f*s, U32(Accent));
        draw.AddText(new(top.X + 18*s, center - LineH/2), U32(Accent), "F O R M A   /   C L O S E T");
        var count = Index.All.Length;
        var title = count == 0 ? T("Indexing…","Einlesen…") : $"{count:N0} " + T("pieces","Teile");
        if (available > 630*s)
            draw.AddText(new(top.X + 18*s + ImGui.CalcTextSize("F O R M A   /   C L O S E T").X + 16*s, center - LineH/2), U32(Faint), title);
        var status = _link.Listening ? (_link.Connected ? T("Stylist connected","Stylist verbunden") : T("Waiting for chat","Warte auf Chat")) :
            T("Connect assistant","Assistent verbinden");
        var connectWidth = ImGui.CalcTextSize(status).X + 51*s;
        ImGui.SetCursorScreenPos(new(top.X + available - connectWidth, top.Y));
        if (Button(status, new(connectWidth, rowHeight), _link.Listening ? Kind.Primary : Kind.Ghost, Fa.Link, true, "##connect"))
        {
            Navigate(Section.Settings);
            _setup.ShowConnection();
        }
        var tabs = (available - Spacing * 4) / 5;
        void Tab(Section section, Fa icon, string title)
        {
            if (section != Section.Wardrobe) ImGui.SameLine();
            if (Button(title, new(tabs, rowHeight + 2*s), _section == section ? Kind.Primary : Kind.Secondary,
                tabs >= ImGui.CalcTextSize(title).X + 49*s ? icon : Fa.None, true, "##tab"+section)) Navigate(section);
        }
        Tab(Section.Wardrobe, Fa.Tshirt, T("Wardrobe","Garderobe"));
        Tab(Section.Outfits, Fa.Bookmark, T("Outfits","Outfits")+ (HasSuggestion()?"  •":""));
        Tab(Section.Stylist, Fa.WandMagicSparkles, "Stylist" + (_desk.OutputIsNew ? "  •" : ""));
        Tab(Section.Studio, Fa.Images, "Studio");
        Tab(Section.Settings, Fa.Cog, T("Settings","Einstellungen"));
        Divider();

        if(Room.WearingFit && ImGui.SmallButton(T("End temporary outfit fit","Vorübergehende Anpassung beenden")))Room.ReleaseFit();
        float mainHeight = Math.Max(120*s, Height - rowHeight - LineH - 34*s);
        float rail = Math.Clamp(available * .313f, 226*s, 332*s);
        bool showRail = _section is not (Section.Settings or Section.Studio);
        bool content = ImGui.BeginChild("##work" + _section, new Vector2(showRail ? available - rail - Spacing : available, mainHeight), false);
        try
        {
            if (content)
            {
                if (_section == Section.Wardrobe) Wardrobe();
                else if (_section == Section.Stylist) Stylist();
                else if (_section == Section.Outfits) Outfits();
                else if (_section == Section.Studio) OutfitStudio();
                else Settings();
            }
        }
        finally { ImGui.EndChild(); }
        if (showRail)
        {
            ImGui.SameLine();
            bool visible = BeginPanel("##outfitRail", new(0, mainHeight), true);
            try { if (visible) Rail(); }
            finally { ImGui.EndChild(); }
        }
        Divider();
        Footer(rowHeight);
        SavePopup();
        KeepPopup();
        PriorityWindow();
    }

    private Ensemble? Active()
    {
        if (_section is Section.Stylist or Section.Studio && _desk.Selection != null) return _desk.Selection;
        if (_desk.DraftTarget() is { } current) return current;
        return _desk.Draft.Count==0 ? null : new(T("My outfit","Mein Outfit"), "", _desk.Draft.ToArray());
    }

    private void Footer(float h)
    {
        var target = Active();
        var width = Width;
        var small = width < 680*S;
        float b = Math.Min(142*S, (width - 100*S - 4*Spacing) / 4);
        var trying = _desk.HasPreview;
        if (Button(T("Try on","Anprobieren"), new(b, h), trying ? Kind.Secondary : Kind.Primary,
            small ? Fa.None : Fa.Eye, target != null && !Room.Busy && Room.Ready && Room.Problem == "", "##try"))
        {
            _confirmKeep = null;
            _desk.Try(target!);
        }
        Hint(T("Temporary equipment preview. Your current outfit comes back when you close the window.",
            "Temporäre Vorschau. Beim Schließen kehrt dein ursprüngliches Outfit zurück."));
        ImGui.SameLine();
        if (Button(T("Revert","Zurück"), new(b, h), Kind.Ghost, small ? Fa.None : Fa.Undo, trying, "##return"))
        {
            _confirmKeep = null;
            _desk.Revert();
        }
        ImGui.SameLine();
        if (Button(T("Save","Speichern"), new(b, h), Kind.Ghost, small ? Fa.None : Fa.Bookmark, target != null, "##save"))
            BeginSave(target!);
        Hint(T("Save these clothing choices in Forma Closet without wearing them.",
            "Die Auswahl in Forma Closet speichern, ohne sie anzuziehen."));
        ImGui.SameLine();
        if (Button("", new(38*S, h), Kind.Ghost, Fa.History, Room.CanUndo && !Room.Busy && !trying, "##undo")) Room.Undo();
        Hint(T("Undo the last change in Forma Closet.","Letzte Änderung in Forma Closet rückgängig machen."));
        ImGui.SameLine();
        bool different = _desk.CanKeep && !_desk.CanKeepTarget(target);
        float last = Math.Max(b, 132*S);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Width - last);
        if (Button(T("Keep","Behalten"), new(last, h),
            trying && !different ? Kind.Primary : Kind.Secondary, Fa.Check, _desk.CanKeep && !different, "##keep"))
        {
            _desk.ContinueFit=false;
            _confirmKeep = _desk.PreviewSettings;
            ImGui.OpenPopup("##keepOutfit");
        }
        Hint(T("Review which pieces to keep in Penumbra and Glamourer.",
            "Prüfe, welche Teile du in Penumbra und Glamourer übernehmen möchtest."));
        var status = _desk.Error != null ? Explain(_desk.Error) :
            Room.Problem != "" ? Room.Problem : Room.Busy ? T("Waiting for redraw…","Warte auf Neuzeichnung…") :
            different ? T("The selection changed. Try it on before keeping.","Auswahl geändert. Bitte vor dem Behalten erneut anprobieren.") :
            _desk.Notice ?? (_desk.Preview is { } preview ? T("Trying on  ·  ","Vorschau  ·  ") + preview.Title :
            Room.Status.Length > 0 ? Room.Status :
            T("Click a piece to build a look. Right-click for details.", "Klicke auf ein Teil für deinen Entwurf. Rechtsklick für Details."));
        Label(status, _desk.Error != null || Room.Failed ? Bad : Room.Problem != "" || different ? Warn : trying ? Accent : Muted);
    }

    private void KeepPopup()
    {
        if (!ImGui.BeginPopup("##keepOutfit")) return;
        try
        {
            if (_confirmKeep == null || !ReferenceEquals(_confirmKeep,_desk.PreviewSettings) || !_desk.CanKeepTarget(Active()))
            {
                ImGui.CloseCurrentPopup();
                return;
            }
            _theme.HeadingText(T("Keep this outfit?","Dieses Outfit behalten?"));
            ImGui.TextColored(Accent,Short(_confirmKeep.Title,360*S));
            ImGui.PushTextWrapPos(380*S);
            ImGui.TextUnformatted(T("This will update your active Penumbra collection and Glamourer equipment.",
                "Ändert deine aktive Penumbra-Sammlung und die Ausrüstung in Glamourer."));
            ImGui.PopTextWrapPos();
            if (_desk.PreviewSettings?.Shape is { } shape)
            {
                ImGui.TextColored(Gold,Short("Forma · "+shape.Name+"  v"+shape.Revision,360*S));
                ImGui.PushTextWrapPos(380*S);
                ImGui.TextUnformatted(T("Also remember this shape in Forma. If the editor is open, wear starts when you close it.",
                    "Diese Form auch in Forma übernehmen. Bei offenem Editor wird sie nach dem Schließen getragen."));
                ImGui.PopTextWrapPos();
            }
            if (_confirmKeep.Fit!=default)
            {
                var continueFit=_desk.ContinueFit;
                if(ImGui.Checkbox(T("Continue temporary fit while worn","Anpassung beim Tragen beibehalten"),ref continueFit))
                    _desk.ContinueFit=continueFit;
                ImGui.PushTextWrapPos(380*S);
                ImGui.TextUnformatted(T("Ends when clothing changes or Closet closes. Otherwise Keep removes the temporary fit.",
                    "Endet bei Kleidungswechsel oder Schließen des Fensters. Sonst entfernt Behalten die Anpassung."));
                ImGui.PopTextWrapPos();
            }
            if (_desk.PreviewSettings is { Options.Count: > 0 } edited)
                ImGui.TextColored(Gold, T("Includes changed mod groups","Geänderte Mod-Gruppen") +
                    $" · {edited.Options.Values.Sum(g => g.Count)}");
            if (_desk.PreviewSettings is { Dyes.Count: > 0 } dyed)
                ImGui.TextColored(Gold,T("Dyed pieces","Gefärbte Teile") + " · " + dyed.Dyes.Count);
            var order=PlanFor(_confirmKeep);
            if(order?.Rows.Any(r=>r.Conflict || r.AtLimit)==true || _confirmKeep.Pieces.Any(p=>Room.Mismatch(p.Slot)!=null))
                ImGui.TextColored(Gold,T("Check overlapping mods before keeping.","Prüfe Überschneidungen vor dem Behalten."));
            foreach (var pick in _confirmKeep.Pieces)
            {
                string piece = Index.ByKey[pick.Key].Name;
                if (_desk.PreviewSettings?.BaseItems.TryGetValue(pick.Slot,out var itemId) == true &&
                    Room.BaseItems(pick.Key).Items.FirstOrDefault(v => v.Id == itemId) is { } choice)
                    piece = choice.Name + "  ·  " + piece;
                if (_desk.PreviewSettings?.Dyes.TryGetValue(pick.Slot,out var pair) == true)
                    piece += " · " + DyeLabel(pair.First) + (pair.Second == 0 ? "" : " / " + DyeLabel(pair.Second));
                var values=order?.For(pick.Key.Mod) is { } row?$"{row.Before.Value} → {row.Value}  ·  ":"";
                ImGui.TextColored(Muted,Short($"{Slots.Label(pick.Slot)}  ·  {values}{piece}",360*S));
                Hint(piece);
            }
            if (ActionButton("confirmKeep",T("Keep outfit","Outfit behalten"),Fa.Check,0,true))
            {
                _desk.Keep();
                _confirmKeep = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ActionButton("cancelKeep",T("Cancel","Abbrechen"),Fa.Times)) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
    }

    private void BeginSave(Ensemble target)
    {
        _saveCandidate = ReferenceEquals(target,_desk.Preview) ? _desk.PreviewSettings : target;
        if(_section==Section.Studio && _saveCandidate!=null)_saveCandidate=_saveCandidate with {Angle=_viewAngle};
        _saveName = target.Title;
        _saveCollection = target.Collection;
        _replaceLook = null;
        _saveOpen = true;
    }

    private void SavePopup()
    {
        if (_saveOpen) { ImGui.OpenPopup("##storeLook"); _saveOpen = false; }
        if (!ImGui.BeginPopup("##storeLook")) return;
        try
        {
            _theme.HeadingText(T("Save outfit","Outfit speichern"));
            ImGui.SetNextItemWidth(310*S);
            ImGui.InputText("##newTitle", ref _saveName, 60);
            SaveCollectionFields();
            if (_replaceLook == null && ActionButton("saveNow", T("Save outfit","Speichern"), Fa.Save, 0, true, !string.IsNullOrWhiteSpace(_saveName)) && _saveCandidate != null)
            {
                if (_desk.SaveLook(_saveCandidate with { Title = _saveName, Collection = _saveCollection }))
                {
                    _saveCandidate = null;
                    ImGui.CloseCurrentPopup();
                }
            }
            ImGui.SameLine();
            if (ActionButton("abortSave", T("Cancel","Abbrechen"), Fa.Times)) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
    }

    private static string Explain(string code) => code switch
    {
        "invalid_priority" => T("Check the range, rule, slot locks and protection.","Prüfe Bereich, Regel, Sperren und Schutz."),
        "priority_disabled" => T("Enable priority suggestions for this connection first.","Erlaube zuerst Prioritätsvorschläge für diese Verbindung."),
        "priority_protected" => T("A protected priority takes precedence. Review priorities or try another base item.","Eine geschützte Priorität hat Vorrang. Prüfe Prioritäten oder wähle ein anderes Basisteil."),
        "priority_changed" => T("Could not confirm all changes. Review the current priorities and Undo status.","Änderungen nicht bestätigt. Prüfe aktuelle Prioritäten und Rückgängig-Status."),
        "forma_unavailable" or "shapes_disabled" => T("Enable wardrobe access in Forma or unlink the shape.","Aktiviere die Freigabe in Forma oder löse die Verknüpfung."),
        "invalid_fit" => T("Use a fit value between −25 and 25.","Wähle Werte zwischen −25 und 25."),
        "fit_disabled" => T("Enable wardrobe access and temporary fit in Forma settings.","Erlaube Garderobenzugriff und vorübergehende Anpassungen in Forma."),
        "incompatible_fit" => T("A fit control is missing or protected. Reset it and try again.","Ein Regler fehlt oder ist geschützt. Setze ihn zurück."),
        "photo_storage" => T("Could not update the local lookbook. Check file access.","Das lokale Fotobuch konnte nicht aktualisiert werden. Prüfe den Dateizugriff."),
        "invalid_recipe" => T("Invalid or oversized outfit code. Check the names and options.","Ungültiger oder zu großer Outfit-Code. Prüfe Namen und Optionen."),
        "ambiguous_recipe" => T("Multiple garments match. Resolve duplicates before importing.","Mehrere Treffer. Prüfe vor dem Import die Duplikate."),
        "stale_shape" => T("Select the saved shape again. The revision changed.","Wähle die gespeicherte Form erneut. Die Version hat sich geändert."),
        "editor_busy" or "occupied" => T("Finish the edit or check locks in Forma.","Beende die Bearbeitung oder prüfe Sperren in Forma."),
        "invalid_rig" => T("Check skeleton warnings in Forma before trying this look.","Prüfe vor der Anprobe die Skelettwarnungen in Forma."),
        "incompatible_shape" => T("Convert this preset for your skeleton in Forma.","Konvertiere diese Vorlage für dein Skelett in Forma."),
        "lease_lost" or "profile_unavailable" => T("The linked preview ended. Check Forma and Customize+.","Die Vorschau wurde beendet. Prüfe Forma und Customize+."),
        "invalid_base" => T("That base item is unavailable. Choose a different version.","Der Basisgegenstand fehlt. Wähle eine andere Version."),
        "invalid_option" => T("One of the mod options has changed. Check the available choices.","Eine Mod-Option hat sich geändert. Prüfe die Auswahl."),
        "invalid_dye" => T("Check the dye channels for this version. Reset its dyes before switching.","Prüfe die Farbkanäle dieser Version. Setze vor dem Wechsel ihre Farben zurück."),
        "base_conflict" => T("A base item covers another selected slot. Change the version or the outfit.","Ein Basisgegenstand verdeckt einen anderen Platz. Wechsle Version oder Outfit."),
        "slot_conflict" => T("Slot in use. Right-click the piece to replace it.","Platz belegt. Rechtsklick zum Ersetzen."),
        "duplicate_garment" => T("That garment is already in the outfit.","Dieses Teil ist bereits im Outfit."),
        "locked_slot" => T("This mod also uses a locked slot. Unlock it first.","Diese Mod nutzt einen gesperrten Platz."),
        "draft_overlaps_lock" => T("Remove the draft piece before locking this slot.","Entferne zuerst das Teil aus dem Entwurf."),
        "no_combinations" => T("No new combinations. Try fewer locks or different filters.","Keine neuen Kombinationen. Löse Sperren oder ändere die Filter."),
        "manual_preview_active" => T("Revert your current preview first.","Beende zuerst deine aktuelle Vorschau."),
        "preview_failed" => T("Preview failed. Check Penumbra and Glamourer.","Vorschau fehlgeschlagen. Prüfe Penumbra und Glamourer."),
        "duplicate_outfit" => T("Choose different outfits for comparison.","Wähle verschiedene Outfits zum Vergleich."),
        "busy" => T("Wait for the character to finish redrawing.","Warte auf das Neuzeichnen der Figur."),
        "in_use" => T("Another preview is using this clothing. End it first.","Eine andere Vorschau nutzt diese Kleidung."),
        "open_mod" => T("Could not open this mod in Penumbra.","Diese Mod konnte nicht in Penumbra geöffnet werden."),
        "missing_draft_piece" => T("The proposal is missing a piece from your draft.","Ein Teil aus deinem Entwurf fehlt."),
        "excluded_item" => T("This piece is excluded from styling.","Dieses Teil ist für den Stylisten ausgeschlossen."),
        "saved_full" => T("The saved wardrobe is full. Remove one of the 250 looks.","250 Outfits gespeichert. Entferne zuerst eines davon."),
        _ => T("This outfit is unavailable. Check your pieces and refresh the wardrobe.","Dieses Outfit ist nicht verfügbar. Prüfe deine Auswahl und aktualisiere die Garderobe.")
    };
}
