using System.Numerics;
using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using FormaCloset.Core;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private bool _onlyPicks;
    private Origin _shelfView = Origin.Saved;
    private SavedOutfit? _repair;
    private void Rail()
    {
        var selected = _section == Section.Stylist ? _desk.Selection : null;
        var shown = selected ?? (_desk.Draft.Count==0 ? _desk.PreviewSettings : null);
        bool board = shown!=null;
        IReadOnlyList<Pick> choices = board ? shown!.Pieces : _desk.Draft;
        _theme.HeadingText(selected!=null ? T("Selected outfit","Gewähltes Outfit") :
            board ? T("Trying on","Vorschau") : T("Your outfit","Dein Outfit"));
        var width = Width;
        var chipHeight = ImGui.GetFrameHeight();
        var chipWidth = (width - Spacing) / 2;
        if (Button(T("All slots","Alle Plätze"), new(chipWidth,chipHeight), !_onlyPicks ? Kind.Primary : Kind.Secondary,
            Fa.None, true, "##allSlots")) _onlyPicks = false;
        ImGui.SameLine();
        if (Button(T("Picks","Auswahl") + $"  {choices.Count}", new(chipWidth,chipHeight), _onlyPicks ? Kind.Primary : Kind.Secondary,
            Fa.None, true, "##picks")) _onlyPicks = true;
        var h = Math.Max(115*S, Height - 2*chipHeight - 30*S - 2*LineH);
        bool draw = ImGui.BeginChild("##clothingRows", new Vector2(0,h), false);
        try
        {
            if (draw)
            {
                if (_onlyPicks && choices.Count == 0) Wrap(T("Add a piece from the wardrobe.","Füge ein Teil aus der Garderobe hinzu."));
                for (int i = 0; i < 10; ++i)
                {
                    Pick? pick = null;
                    foreach (var choice in choices)
                        if (choice.Slot == i) { pick = choice; break; }
                    if (_onlyPicks && pick == null) continue;
                    GearRow(i, pick, board);
                }
            }
        }
        finally { ImGui.EndChild(); }
        if (board)
        {
            if (ActionButton("asDraft", T("Edit this outfit","Outfit bearbeiten"), Fa.Pen, Width))
                if (_desk.EditDraft(shown!) == null) Navigate(Section.Wardrobe);
        }
        else
        {
            if (ActionButton("clearDraft", T("Clear draft","Entwurf leeren"), Fa.Times, Width, false, choices.Count > 0))
                _desk.LoadDraft([]);
        }
        if(ActionButton("outfitOrder",T("Priorities","Prioritäten"),Fa.LayerGroup,Width))OpenPriorities();
        Wrap(T("Lock a slot to keep what you wear.","Sperre Plätze, die bleiben sollen."), Faint);
    }

    private void GearRow(int slot, Pick? picked, bool board)
    {
        var worn = _desk.Worn.FirstOrDefault(e => e.Slot == slot);
        bool locked = _desk.IsLocked(slot);
        var key = picked?.Key ?? worn?.Key;
        var g = key is { } k ? Index.ByKey.GetValueOrDefault(k) : null;
        bool drafted = picked.HasValue;
        var name = drafted ? g?.Name ?? T("Missing","Fehlt") : worn?.Name ?? T("Unchanged","Unverändert");
        var color = locked ? Gold : drafted ? Accent : Faint;
        var size = new Vector2(Width, 2 * LineH + 10*S);
        bool clicked = ImGui.InvisibleButton("##gear"+slot, size);
        bool hot = ImGui.IsItemHovered();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        bool remove = drafted && !board;
        var icon = remove ? Fa.Times : locked ? Fa.Lock : Fa.Unlock;
        float trailing = 28*S;
        bool overIcon = hot && ImGui.GetMousePos().X >= max.X - trailing;
        draw.AddRectFilled(min, max, U32(hot ? Hover : drafted ? Theme.Card : Bg, hot || drafted ? 1f : .52f), 8*S);
        float start = min.X + 8*S;
        if (g != null && size.X > 190*S)
        {
            var side = size.Y - 6*S;
            var at = min + new Vector2(3,3)*S;
            Artwork(g.Key, at, at+new Vector2(side), 6*S);
            start += side;
        }
        draw.AddText(new(start,min.Y+3*S), U32(color), Slots.Label(slot));
        draw.AddText(new(start,min.Y+4*S+LineH), U32(drafted ? Text : Muted), Short(name, max.X-start-trailing));
        Icons.Draw(draw, new Vector2(max.X - trailing*.5f, (min.Y+max.Y)*.5f)-Icons.Size(icon)/2,
            U32(overIcon ? remove ? Bad : Accent : locked ? Gold : Faint), icon);
        if (!hot) return;
        Hint(overIcon ? (remove ? T("Remove from draft","Aus Entwurf entfernen") : _desk.HasPreview ?
            T("Revert before changing locks.","Beende die Vorschau, um Sperren zu ändern.") :
            locked ? T("Unlock this slot","Platz entsperren") : T("Protect your current item","Aktuelles Teil schützen")) :
            name + "\n" + (g != null ? T("Details and mod options","Details und Mod-Optionen") : T("Browse this slot","Platz durchsuchen")));
        if (!clicked) return;
        if (overIcon)
        {
            if (remove) _desk.Remove(slot);
            else _desk.ToggleLock(slot);
        }
        else if (g != null) ShowDetails(g);
        else { ResetFilters(); _slot = slot; Navigate(Section.Wardrobe); }
    }

    private void IntentPicker()
    {
        float col=Math.Max(1,(Width-2*Spacing)/3);
        string Field(string id,string hint,string value,IEnumerable<string> options)
        {
            ImGui.SetNextItemWidth(col);
            if(ImGui.BeginCombo(id,value==""?hint:StylistIntent.Label(value)))
            {
                if(ImGui.Selectable(hint,value==""))value="";
                foreach(var key in options)
                    if(ImGui.Selectable(StylistIntent.Label(key),key==value))value=key;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            return value;
        }
        var old=_desk.Intent;
        string occasion=Field("##occasion",T("Occasion","Anlass"),old.Occasion,StylistIntent.Events.Keys);
        string style=Field("##aesthetic",T("Aesthetic","Ästhetik"),old.Aesthetic,StylistIntent.Aesthetics.Keys);
        int slot=old.Slot;
        ImGui.SetNextItemWidth(col);
        var all=T("Whole outfit","Ganzes Outfit");
        if(ImGui.BeginCombo("##requestSlot",slot<0?all:Slots.Label(slot)))
        {
            if(ImGui.Selectable(all,slot<0))slot=-1;
            for(int i=0;i<Slots.Names.Length;i++)
                if(ImGui.Selectable(Slots.Label(i),slot==i))slot=i;
            ImGui.EndCombo();
        }
        _desk.Intent=new(occasion,style,slot);
        if(_desk.Intent!=old)_desk.Changed();
    }

    // Derive the page from the selected choice so remote previews and
    // both views stay in sync. Navigation never requests a try-on.
    private int SuggestionPage(int count)
    {
        if(count<=3)return 0;
        var pages=(count+2)/3;
        var width=(Width-(pages-1)*Spacing)/pages;
        for(int p=0;p<pages;p++)
        {
            if(p>0)ImGui.SameLine();
            int first=3*p,last=Math.Min(count-1,first+2);
            string label=first==last?$"{(char)('A'+first)}":$"{(char)('A'+first)}–{(char)('A'+last)}";
            if(Button(label,new(width,ImGui.GetFrameHeight()),_desk.Selected/3==p?Kind.Primary:Kind.Secondary,
                Fa.None,true,"##suggestions"+p))_desk.Select(first);
            Hint(string.Join("\n",_desk.Board.Skip(first).Take(3).Select((v,i)=>$"{(char)('A'+first+i)} · {v.Title}")));
        }
        return _desk.Selected/3*3;
    }

    private void Stylist()
    {
        IntentPicker();
        var width = Width;
        var h = ImGui.GetFrameHeight();
        var mixW = Math.Min(156*S, width*.38f);
        var countWidth=Math.Min(85*S,width*.21f);
        ImGui.SetNextItemWidth(width-mixW-countWidth-2*Spacing);
        ImGui.InputTextWithHint("##localTerms", T("Local mix · try lace or boots","Lokaler Mix · z. B. Spitze oder Boots"), ref _mixTerms, 120);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(countWidth);
        ImGui.SliderInt("##mixCount",ref _desk.MixCount,1,OutfitDesk.MaxSuggestions,"%d",ImGuiSliderFlags.AlwaysClamp);
        Hint(T("Number of suggestions (1–15)","Anzahl der Vorschläge (1–15)"));
        ImGui.SameLine();
        if (Button(T("Mix outfits","Outfit-Mix"), new(mixW,h), Kind.Secondary, Fa.Dice, Room.Ready, "##mix"))
            _desk.Shuffle(_mixTerms);
        Hint(T("Generate up to 15 combinations locally. Your draft pieces stay in each one.",
            "Erstelle lokal bis zu 15 Kombinationen mit den Teilen deines Entwurfs."));
        if (_desk.Board.Length == 0)
        {
            ImGui.Spacing();
            _theme.TitleText(T("Your personal stylist","Dein persönlicher Stylist"));
            Wrap(T("Start with a favorite piece or an empty draft. Lock the slots you want to keep. Ask Codex or Claude for a few ideas.",
                "Beginne mit einem Lieblingsstück oder einem leeren Entwurf. Sperre Plätze und bitte Codex oder Claude um Vorschläge."));
            ImGui.Spacing();
            if (BeginPanel("##example", new(0, 142*S), true))
            {
                ImGui.TextColored(Accent,T("Try this in your chat","Probiere es im Chat"));
                Wrap(Starter(), Text);
                if (ActionButton("copyStarter", T("Copy prompt","Text kopieren"), Fa.Copy)) CopyPrompt();
            }
            ImGui.EndChild();
            if (ActionButton("goLink", _link.Listening ? T("Connection settings","Verbindung einstellen") : T("Connect Codex or Claude","Codex oder Claude verbinden"),
                    Fa.Link, Width, true)) { Navigate(Section.Settings); _setup.ShowConnection(); }
            Wrap(T("You can also use Mix outfits to combine items from the same set, favorite makers and matching tags on this PC.",
                "Der lokale Mix kombiniert Teile desselben Sets, Ersteller und passende Tags auf diesem PC."), Faint);
            return;
        }
        ImGui.Spacing();
        var local = _desk.Source switch
        {
            Origin.Assistant => T("Stylist picks","Stylist-Auswahl"),
            Origin.Saved => T("Saved outfit","Gespeichertes Outfit"),
            Origin.History => T("History","Verlauf"),
            Origin.Previous => "Mod Closet 2",
            _ => T("Local mix","Lokaler Mix")
        };
        ImGui.TextColored(Accent, local + "   /   " + (_desk.Selected+1) + " " + T("of","von") + " " + _desk.Board.Length);
        ImGui.SameLine();
        if (ImGui.SmallButton(T("Clear ideas","Ideen löschen"))) { _desk.ClearBoard(); return; }
        int start=SuggestionPage(_desk.Board.Length);
        var cols = Math.Min(3,_desk.Board.Length);
        var w = MathF.Floor((Width - (cols-1)*Spacing) / cols);
        var cardH = Math.Clamp(w * 1.16f, 142*S, 225*S);
        for (int i = start; i < Math.Min(start+cols,_desk.Board.Length); ++i)
        {
            if (i > start) ImGui.SameLine();
            if (IdeaCard("idea"+i,_desk.Board[i],new(w,cardH), i == _desk.Selected,i)) _desk.Select(i);
        }
        var look = _desk.Selection!;
        ImGui.Spacing();
        _theme.HeadingText(Short(look.Title, Width*.76f));
        if (look.Reason.Length > 0) Wrap(look.Reason);
        if(_desk.RemotePreview && ReferenceEquals(_desk.Preview,look))
        {
            Label(T("Live corrections","Live-Korrekturen")+$" · {_link.LiveEdits} / {_link.ReviewLimit}",Muted);
            if(_link.Observations.LastOrDefault() is { } observation)
                Wrap(T("Stylist review · ","Stylistenprüfung · ")+observation,Accent);
        }
        ShapePicker(ReferenceEquals(look,_desk.Preview) ? _desk.PreviewSettings! : look);
        FitEditor(ReferenceEquals(look,_desk.Preview) ? _desk.PreviewSettings! : look);
        Feedback(look);
        CheckOutfit(ReferenceEquals(look,_desk.Preview) ? _desk.PreviewSettings! : look);
        if (ReferenceEquals(look,_desk.Preview) && _desk.PreviewSettings is { } current) OutfitDyes(current);
        if (look.Pieces.Any(p => _desk.IsLocked(p.Slot))) Wrap(Explain("locked_slot"), Warn);
        if (look.Pieces.Any(p => Index.ByKey.GetValueOrDefault(p.Key)?.Fit == FitHint.Different))
            Wrap(T("Check the fit. Some pieces target a different body.","Prüfe die Passform. Andere Körper-Tags vorhanden."), Warn);
        if (_desk.Preview != null && _desk.Preview != look)
            Wrap(T("Try on to switch from the current preview.","Anprobieren wechselt die aktive Vorschau."), Gold);
        if (ActionButton("copyNext", T("Copy prompt","Text kopieren"), Fa.Copy)) CopyPrompt();
        ImGui.SameLine();
        if (ActionButton("mixAgain", T("New mix","Neuer Mix"), Fa.Dice, 0, false, Room.Ready)) _desk.Shuffle(_mixTerms);
        if (_desk.Source == Origin.Assistant)
            Wrap(T("Keep applies the outfit. Revert or close this window to end a try-on.",
                "Behalten übernimmt das Outfit. Zurück oder Schließen beendet die Vorschau."), Faint);
    }

    private static string Starter() => T(
        "Use Forma Closet to suggest three elegant evening outfits from my wardrobe. Respect my locks and show the choices in the plugin.",
        "Stelle mit Forma Closet drei elegante Abendoutfits zusammen. Beachte meine Sperren und zeige die Auswahl im Plugin.");
    private void CopyPrompt()
    {
        ImGui.SetClipboardText(Starter());
        _desk.Problem(null);
        _desk.Notice = T("Prompt copied. Paste it in Codex or Claude.","Text kopiert. In Codex oder Claude einfügen.");
    }

    private bool IdeaCard(string id, Ensemble look, Vector2 size, bool active, int n)
    {
        var clicked = ImGui.InvisibleButton("##"+id,size);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        var hot = ImGui.IsItemHovered();
        draw.AddRectFilled(min,max,U32(hot ? Hover : Theme.Card),10*S);
        var top = min + new Vector2(5*S);
        var bottom = max - new Vector2(5*S,2*LineH+15*S);
        var picks = look.Pieces.OrderBy(p => p.Slot switch { 1 => 0, 3 => 1, 4 => 2, _ => 3 }).Take(3).ToArray();
        if (picks.Length != 0)
        {
            float splitX = picks.Length == 1 ? bottom.X : top.X + (bottom.X - top.X)*.64f;
            Artwork(picks[0].Key,top,new(splitX,bottom.Y),7*S);
            if (picks.Length > 1)
            {
                var mid = picks.Length == 2 ? bottom.Y : (top.Y+bottom.Y)*.5f - 1.5f*S;
                Artwork(picks[1].Key,new(splitX+3*S,top.Y),new(bottom.X,mid),6*S);
                if (picks.Length > 2) Artwork(picks[2].Key,new(splitX+3*S,mid+3*S),bottom,6*S);
            }
        }
        draw.AddText(new(min.X+9*S,bottom.Y+4*S),U32(active ? Accent : Text),Short(look.Title,size.X-18*S));
        draw.AddText(new(min.X+9*S,bottom.Y+LineH+7*S),U32(Muted),Short($"{look.Pieces.Length} " + T("pieces","Teile"),size.X-18*S));
        draw.AddRect(min,max,U32(active || hot ? Accent : Line),10*S,ImDrawFlags.None,active ? 2*S : 1);
        if (n >= 0)
        {
            var center = min + new Vector2(19,19)*S;
            draw.AddCircleFilled(center,12*S,U32(active ? AccentDeep : Bg));
            var number = ((char)('A'+n)).ToString();
            draw.AddText(center-ImGui.CalcTextSize(number)/2,U32(Text),number);
        }
        if (ReferenceEquals(_desk.Preview, look)) Badge(draw, new(max.X-19*S,min.Y+19*S), Fa.Eye, Accent);
        Hint(look.Title);
        return clicked;
    }

    private void Outfits()
    {
        float w = MathF.Floor((Width - 2*Spacing)/3);
        void Choose(Origin page)
        {
            _shelfView = page;
            _confirmDelete = null;
        }
        if (ActionButton("own", T("My outfits","Meine Outfits"), Fa.None, w, _shelfView == Origin.Saved)) Choose(Origin.Saved);
        ImGui.SameLine();
        if (ActionButton("history",T("History","Verlauf"),Fa.History,w,_shelfView == Origin.History)) Choose(Origin.History);
        ImGui.SameLine();
        if (ActionButton("previous","Mod Closet 2",Fa.None,w,_shelfView == Origin.Previous)) Choose(Origin.Previous);
        if (_shelfView == Origin.Saved) AssignmentPanel();
        if (_shelfView == Origin.Previous)
        {
            Wrap(T("Clothes only. Review each draft before saving it here. Colors, options and automatic gear changes stay in Mod Closet 2.",
                "Nur Kleidung. Prüfe den Entwurf vor dem Speichern. Farben, Optionen und automatische Wechsel bleiben in Mod Closet 2."));
            var looks = _previous();
            if (looks.Count == 0) Wrap(T("No previous clothing looks found.","Keine früheren Kleidungssets gefunden."), Faint);
            for (int i = 0; i < looks.Count; i++)
            {
                var (look, skipped) = looks[i].Resolve(Index, _desk.Locks);
                if (SavedRow(look,i,skipped,null)) break;
            }
        }
        else
        {
            bool history = _shelfView == Origin.History;
            var entries = history ? _desk.History.Entries : Prefs.Saved;
            if (history)
            {
                Wrap(T("Latest 100 suggestions. Review a look and press Save to keep it in My outfits.",
                    "Letzte 100 Vorschläge. Mit Ansehen und Speichern zu Meine Outfits hinzufügen."), Muted);
                if (_desk.History.Failed) Wrap(T("History storage unavailable. New changes are temporary.",
                    "Verlauf nicht verfügbar. Änderungen bleiben nur bis zum Neustart."), Warn);
                if (entries.Count == 0) Wrap(T("New stylist picks and local mixes will appear here.",
                    "Neue Vorschläge und lokale Mixe erscheinen hier."), Faint);
            }
            else if (entries.Count == 0)
            {
                ImGui.Spacing();
                _theme.HeadingText(T("Your saved outfits","Deine gespeicherten Outfits"));
                Wrap(T("Pick clothing or select a stylist suggestion and press Save. Only you can save or delete outfits here.",
                    "Wähle Kleidung oder einen Vorschlag und drücke Speichern. Nur du kannst hier speichern und löschen."));
            }
            if (!history && entries.Count>0) FilterCollections();
            for (int i = 0; i < entries.Count; i++)
            {
                var stored = entries[i];
                if (!history && !CollectionMatch(stored)) continue;
                if (history && (i == 0 || entries[i-1].MadeUtc.ToLocalTime().Date != stored.MadeUtc.ToLocalTime().Date))
                    ImGui.TextColored(Accent, stored.MadeUtc.ToLocalTime().ToString("D"));
                var look = Ensemble.Restore(stored) ?? new(stored.Name, "", []);
                var missing=_desk.RepairSlots(look);
                var valid=look.Pieces.Where(p=>!missing.Contains(p.Slot)).ToArray();
                if (SavedRow(look.WithPieces(valid), i, stored.Pieces.Count-valid.Length, stored)) break;
                if (missing.Length>0 && ReferenceEquals(stored,_repair) && RepairRow(look,missing)) break;
            }
        }
    }

    private (SavedOutfit Source,long Revision,RepairPlan Plan)? _repairs;
    private bool RepairRow(Ensemble look,int[] slots)
    {
        if(_repair==null)return false;
        if(_repairs is not { } last || last.Source!=_repair || last.Revision!=_desk.Revision)
            _repairs=(_repair,_desk.Revision,_desk.SuggestRepair(look,_repair));
        var plan=_repairs.Value.Plan;
        if(plan.Matches.Length>0)
        {
            Label(T("Suggested replacements","Vorgeschlagener Ersatz"),Accent);
            foreach(var m in plan.Matches)
            {
                var why=m.Restored ? T("matching item · settings checked","passendes Teil · Einstellungen geprüft")
                    : m.SameItem ? T("review settings","Einstellungen prüfen") : T("similar item","ähnliches Teil");
                Wrap($"{Slots.Label(m.Slot)} · {m.Item.Name} · {why}",Muted);
            }
            if(plan.Missing>0)Wrap($"{plan.Missing} "+T("still unavailable or locked","weiterhin nicht verfügbar oder gesperrt"),Gold);
            if(ActionButton("repairAll",T("Copy suggestions to draft","Vorschläge in Entwurf kopieren"),Fa.Plus,0,
                true,!_desk.HasPreview && !Room.Busy) && _desk.ApplyRepair(_repair,plan))
            {
                _repair=null;
                _desk.Notice=T("Review the draft before saving a new outfit.","Prüfe den Entwurf vor dem Speichern.");
                Navigate(Section.Wardrobe);
                return true;
            }
        }
        Wrap(T("Choose a slot to find a replacement. This copies the available pieces into a new draft and leaves the original intact.",
            "Wähle einen Platz für Ersatz. Die verfügbaren Teile werden in einen neuen Entwurf kopiert. Das Original bleibt erhalten."),Muted);
        if (_desk.HasPreview) Wrap(T("End the current try-on first.","Beende zuerst die laufende Anprobe."),Gold);
        if (_desk.Draft.Count>0) Wrap(T("This will replace your current draft.","Der aktuelle Entwurf wird ersetzt."),Gold);
        foreach (var slot in slots)
        {
            var locked=_desk.IsLocked(slot);
            if (ActionButton("repair"+slot,Slots.Label(slot)+(locked?T(" · locked"," · gesperrt"):""),
                Fa.Search,0,false,!locked && !_desk.HasPreview && !Room.Busy) && _desk.RepairDraft(look,slot)==null)
            {
                _repair=null;
                ResetFilters();
                _slot=slot;
                _resetScroll=true;
                _desk.Notice=T("Choose a replacement and save the draft as a new look.",
                    "Wähle ein Ersatzteil und speichere den Entwurf als neues Outfit.");
                Navigate(Section.Wardrobe);
                return true;
            }
        }
        Divider();
        return false;
    }

    private bool SavedRow(Ensemble look, int i, int skip, SavedOutfit? stored)
    {
        ImGui.PushID(i);
        try
        {
            var width = Width;
            float artW = Math.Min(118*S,width*.3f);
            var p = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new(artW,94*S));
            if (ImGui.IsItemVisible())
            {
                var parts = look.Pieces.OrderBy(p => p.Slot == 1 ? 0 : p.Slot == 3 ? 1 : 2).Take(2).ToArray();
                for(int n = 0; n < parts.Length; n++)
                    Artwork(parts[n].Key,p+new Vector2(n*artW/parts.Length,0),p+new Vector2((n+1)*artW/parts.Length-3*S,94*S),6*S);
            }
            ImGui.SameLine();
            ImGui.BeginGroup();
            Label(look.Title, Text);
            Label(look.Pieces.Length + T(" pieces"," Teile") + (skip > 0 ? $" · {skip} " +
                T("unavailable or locked","nicht verfügbar oder gesperrt") : ""), skip == 0 ? Muted : Warn);
            bool view = ActionButton("review", T("Review","Ansehen"),Fa.Eye,0,false,look.Pieces.Length>0);
            bool remove = false;
            if (stored != null)
            {
                ImGui.SameLine();
                if (_shelfView==Origin.Saved) CollectionButtons(stored,look);
                bool confirm = ReferenceEquals(_confirmDelete, stored);
                if (Button(confirm ? T("Delete?","Löschen?") : "", new(0,ImGui.GetFrameHeight()+4*S),
                    confirm ? Kind.Danger : Kind.Ghost,Fa.Trash,true,"##delete"))
                {
                    if (confirm) remove = true;
                    _confirmDelete = stored;
                }
                Hint(_shelfView == Origin.History ? T("Remove from history","Aus Verlauf entfernen") :
                    T("Delete this saved outfit","Gespeichertes Outfit löschen"));
            }
            ImGui.EndGroup();
            if (stored!=null && skip>0 && ImGui.SmallButton(T("Find replacements","Ersatz suchen")))
                _repair=ReferenceEquals(_repair,stored)?null:stored;
            if (remove && stored != null)
            {
                if (_shelfView == Origin.History) _desk.History.Remove(stored);
                else
                {
                    if(_desk.Photos?.Remove(stored.Id)==false){_desk.Problem("photo_storage");return false;}
                    Prefs.Saved.Remove(stored);
                    Prefs.Rules.RemoveAll(r=>r.Outfit==stored.Id);
                    _desk.Changed(true);
                }
                _confirmDelete = null;
                return true;
            }
            if (_shelfView==Origin.Saved && ReferenceEquals(stored,_editCollection) && stored!=null) EditCollection(stored);
            if (view && _desk.Present([look], _shelfView) == null)
            {
                Navigate(Section.Stylist);
                return true;
            }
            return false;
        }
        finally { ImGui.PopID(); }
    }
}
