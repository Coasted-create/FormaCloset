using System.Numerics;
using Dalamud.Bindings.ImGui;
using FormaCloset.Core;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private string _search = "", _shelf = "", _set = "", _labels = "", _color = "", _similar = "";
    private int _slot = -1;
    private bool _stars, _sets, _newest, _excluded;
    private (ClothingIndex, SearchFilter, long, int)? _filterStamp;
    private Garment[] _grid = [];
    private bool _resetScroll;

    private void ResetFilters()
    {
        _search = _shelf = _set = _details = _color = _similar = "";
        _slot = -1;
        _stars = _sets = _newest = _excluded = false;
    }

    private void Wardrobe()
    {
        if (_details != "" && Index.ById.TryGetValue(_details, out var item))
        {
            Details(item);
            return;
        }
        _details = "";
        var width = Width;
        var h = ImGui.GetFrameHeight();
        var shelfWidth = Math.Min(158*S, width * .31f);
        ImGui.SetNextItemWidth(width - shelfWidth - h - 2*Spacing);
        ImGui.InputTextWithHint("##find", T("Search pieces, makers, tags…","Teile, Ersteller, Tags…"), ref _search, 100);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(shelfWidth);
        if (ImGui.BeginCombo("##shelves", Short(_shelf != "" && Index.Shelves.TryGetValue(_shelf, out var current)
            ? current.Name : T("All shelves","Alle Regale"), shelfWidth - 46*S)))
        {
            if (ImGui.Selectable(T("All shelves","Alle Regale"), _shelf == "")) _shelf = "";
            foreach (var (id, info) in Index.Shelves)
                if (ImGui.Selectable($"{info.Name}  ·  {info.Count}##shelf{id}", _shelf == id)) _shelf = id;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (Button("", new(h, h), Kind.Ghost, Fa.Times, true, "##clearFilters")) ResetFilters();
        Hint(T("Reset filters","Filter löschen"));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 8)*S);
        bool filterChanged = false;
        if (Button("", new(34*S, h), _stars ? Kind.Primary : Kind.Secondary, Fa.Star, true, "##starred")) _stars = !_stars;
        Hint(T("Favorites only","Nur Favoriten"));
        ImGui.SameLine();
        if (Button("", new(34*S, h), _sets ? Kind.Primary : Kind.Secondary, Fa.LayerGroup, true, "##sets")) _sets = !_sets;
        Hint(T("Multi-piece sets","Mehrteilige Sets"));
        ImGui.SameLine();
        if (Button("", new(34*S, h), _newest ? Kind.Primary : Kind.Secondary, Fa.History, true, "##recent")) _newest = !_newest;
        Hint(T("Newest first","Neueste zuerst"));
        ImGui.SameLine();
        if (Button("", new(34*S, h), _excluded ? Kind.Primary : Kind.Secondary, Fa.EyeSlash, true, "##hidden")) _excluded = !_excluded;
        Hint(T("Pieces excluded from the stylist","Vom Stylisten ausgeschlossene Teile"));
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Clamp(Width - 75*S, 95*S, 142*S));
        if (ImGui.BeginCombo("##slot", _slot == -1 ? T("All slots","Alle Plätze") : Slots.Label(_slot)))
        {
            if (ImGui.Selectable(T("All slots","Alle Plätze"), _slot == -1)) _slot = -1;
            for (int i = 0; i < 10; ++i) if (ImGui.Selectable(Slots.Label(i), _slot == i)) _slot = i;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ColorFilter(h);
        ImGui.PopStyleVar();
        if(_similar!="" && !Index.ById.ContainsKey(_similar))_similar="";
        var filter = new SearchFilter(_search, _shelf, _slot, _stars, _sets, _excluded, _newest, _set, _color,_similar);
        var stamp = (Index, filter, _desk.Revision, _color.Length+_similar.Length+_search.Length==0 ? 0 : _desk.ColorVersion);
        if (_filterStamp != stamp)
        {
            filterChanged = _filterStamp?.Item2 != filter;
            _filterStamp = stamp;
            _grid = Index.Search(filter, Prefs, 0, false, 0, int.MaxValue).Results;
        }
        ImGui.SameLine();
        var number = _grid.Length.ToString("N0");
        var room = Width - ImGui.CalcTextSize(number).X - 2*S;
        if (room >= 0)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Muted, number);
        }
        if (_similar!="" && Index.ById.TryGetValue(_similar,out var match) &&
            ActionButton("similar",T("Similar to ","Ähnlich wie ")+Short(match.Name,Width-180*S),Fa.Times)) _similar="";
        if (_set.Length != 0 && ActionButton("allpieces", T("Back to all sets","Alle Sets"), Fa.ArrowLeft)) _set = "";
        if (_grid.Length == 0)
        {
            ImGui.Spacing();
            _theme.HeadingText(Index.All.Length == 0 ? T("Your wardrobe","Deine Garderobe") :
                _desk.ReadingColors && _color!="" ? T("Reading colors…","Farben werden ermittelt…") : T("No pieces found","Keine Treffer"));
            Wrap(Index.All.Length == 0 ? (Room.Problem != "" ? Room.Problem :
                T("Reading Penumbra clothing for your character…","Lese Penumbra-Kleidung für deine Figur…")) :
                T("Clear the filters or choose a different shelf.","Lösche die Filter oder wähle ein anderes Regal."));
            if (ActionButton("clearEmpty", T("Clear filters","Filter löschen"), Fa.Filter)) ResetFilters();
            ImGui.SameLine();
            if (ActionButton("scanEmpty", T("Rescan","Einlesen"), Fa.Sync, 0, false, !_desk.HasPreview)) Room.Rescan();
            return;
        }

        bool visible = ImGui.BeginChild("##clothes", Vector2.Zero, false, ImGuiWindowFlags.AlwaysVerticalScrollbar);
        try
        {
            if (!visible) return;
            if (filterChanged || _resetScroll) { ImGui.SetScrollY(0); _resetScroll = false; }
            var w = Width;
            int columns = Math.Clamp((int)((w + Spacing) / (143*S)), 2, 8);
            float cardWidth = MathF.Floor((w - (columns - 1) * Spacing) / columns);
            float cardHeight = MathF.Floor(Math.Clamp(cardWidth * 1.07f, 104*S, 225*S) + 2*LineH + 17*S);
            float step = cardHeight + ImGui.GetStyle().ItemSpacing.Y;
            int rows = (_grid.Length + columns - 1) / columns;
            int start = Math.Clamp((int)(ImGui.GetScrollY() / step) - 1, 0, Math.Max(0,rows-1));
            int end = Math.Min(rows, start + (int)(ImGui.GetWindowHeight() / step) + 4);
            var origin = ImGui.GetCursorPos();
            if (start > 0) ImGui.SetCursorPosY(origin.Y + start * step);
            for (var row = start; row < end; row++)
            {
                for (var col = 0; col < columns && row*columns+col < _grid.Length; col++)
                {
                    if (col > 0) ImGui.SameLine();
                    Tile(_grid[row*columns+col], new(cardWidth, cardHeight));
                }
            }
            if (end < rows) ImGui.Dummy(new(1, (rows-end)*step - ImGui.GetStyle().ItemSpacing.Y));
        }
        finally { ImGui.EndChild(); }
    }

    private void ShowDetails(Garment g)
    {
        Navigate(Section.Wardrobe);
        _details = g.Id;
        _labels = g.Label(Prefs);
    }

    private void ColorFilter(float h)
    {
        var label=_color=="" ? T("Color","Farbe") : PreviewPalette.Label(_color);
        float w=Math.Clamp(Width-55*S,36*S,130*S);
        if (Button(w<ImGui.CalcTextSize(label).X+44*S ? "" : label,new(w,h),
            _color=="" ? Kind.Secondary : Kind.Primary,Fa.Palette,true,"##color"))
            ImGui.OpenPopup("##clothingColors");
        Hint(T("Filter by estimated thumbnail color. Dyes may change the result.",
            "Nach geschätzter Vorschaufarbe filtern. Färbungen können abweichen."));
        if(!ImGui.BeginPopup("##clothingColors")) return;
        try
        {
            ImGui.TextColored(Accent,T("Preview colors","Vorschaufarben"));
            ImGui.Dummy(new(195*S,1));
            if(ImGui.Selectable(T("All colors","Alle Farben"),_color=="")) _color="";
            var totals=new int[PreviewPalette.Families.Length];
            foreach(var garment in Index.All)
                foreach(var c in garment.Colors)
                    if(Array.IndexOf(PreviewPalette.Families,c.Name) is var ix and >= 0) totals[ix]++;
            for(int i=0;i<totals.Length;i++)
            {
                string family=PreviewPalette.Families[i];
                if(ImGui.Selectable("       "+PreviewPalette.Label(family)+"   ·   "+totals[i]+"##"+family,_color==family))
                    _color=family;
                var middle=ImGui.GetItemRectMin()+new Vector2(12*S,ImGui.GetItemRectSize().Y/2);
                ImGui.GetWindowDrawList().AddCircleFilled(middle,6*S,U32(Rgb(PreviewPalette.Examples[i])));
                ImGui.GetWindowDrawList().AddCircle(middle,6*S,U32(Faint,.68f));
            }
            if(_desk.ReadingColors) ImGui.TextColored(Muted,T("Reading colors…","Farben werden ermittelt…"));
            else if(totals.Sum()==0) ImGui.TextColored(Faint,T("No preview colors yet","Noch keine Vorschaufarben"));
        }
        finally { ImGui.EndPopup(); }
    }

    private void Tile(Garment item, Vector2 size)
    {
        var picked = _desk.Draft.Any(p => p.Key == item.Key);
        bool fav = item.Favorite(Prefs);
        bool locked = (item.PackageMask & _desk.Locks) != 0;
        var clicked = ImGui.InvisibleButton("##tile" + item.Id, size);
        var hot = ImGui.IsItemHovered();
        var a = ImGui.GetItemRectMin();
        var b = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        var r = 11 * S;
        draw.AddRectFilled(a,b,U32(hot ? Hover : Theme.Card),r);
        var bottom = b.Y - 2 * LineH - 17 * S;
        Artwork(item.Key, a + new Vector2(3,3)*S, new(b.X-3*S,bottom), 9*S);
        draw.AddRect(a,b,U32(picked || hot ? Accent : Line, picked ? 1f : .76f), r, ImDrawFlags.None, picked ? 2*S : 1);
        var star = new Vector2(b.X-18*S,a.Y+18*S);
        bool overStar = hot && Vector2.Distance(ImGui.GetMousePos(), star) < 15*S;
        if (fav || hot) Badge(draw, star, Fa.Star, fav || overStar ? Gold : Muted);
        if (picked || locked || Prefs.Excluded.Contains(item.StorageKey))
            Badge(draw, a + new Vector2(18,18)*S, picked ? Fa.Check : locked ? Fa.Lock : Fa.EyeSlash, picked ? Accent : Warn);
        var text = a.X+9*S;
        draw.AddText(new(text,bottom+5*S), U32(Text), Short(item.Name, size.X-18*S));
        var slotLabel = Slots.Label(Slots.All(item.SlotsMask).First());
        var caption = item.ShelfName == slotLabel ? slotLabel : item.ShelfName + " · " + slotLabel;
        draw.AddText(new(text,bottom+LineH+8*S), U32(picked ? Accent : Muted), Short(caption, size.X-18*S));
        if (hot)
        {
            Hint(overStar ? T("Toggle favorite","Favorit umschalten") : item.Name + "\n" +
                (item.Author == "" ? "" : item.Author + " · ") + caption + "\n" +
                T("Click to add or remove. Right-click for details.","Klick zum Hinzufügen oder Entfernen. Rechtsklick für Details."));
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) ShowDetails(item);
        }
        if (!clicked) return;
        if (overStar) _desk.Favorite(item);
        else if (picked) _desk.Remove(_desk.Draft.First(p => p.Key == item.Key).Slot);
        else if (_desk.Add(item, _slot) is "slot_conflict" or "duplicate_garment") ShowDetails(item);
    }

    private static void Badge(ImDrawListPtr draw, Vector2 center, Fa icon, Vector4 color)
    {
        draw.AddCircleFilled(center, 13*S, U32(Bg, .9f));
        Icons.Draw(draw, center - Icons.Size(icon)/2, U32(color), icon);
    }

    private void Artwork(PartKey key, Vector2 min, Vector2 max, float r)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, U32(Panel), r);
        if (_picture(key) is { Width: > 0, Height: > 0 } tex)
        {
            var size = new Vector2(tex.Width, tex.Height);
            // Preserve the silhouette. Overscan at most 5% for similar aspect ratios.
            var bounds = max - min;
            var scale = Math.Min(bounds.X / size.X, bounds.Y / size.Y);
            size *= scale;
            var p = (min + max - size) / 2;
            draw.AddImageRounded(tex.Texture, p, p+size, Vector2.Zero, Vector2.One, uint.MaxValue, Math.Min(r, 6*S));
        }
        else
        {
            var icon = key.Socket switch
            {
                Socket.Feet => Fa.ShoePrints, Socket.Hands => Fa.HandSparkles, Socket.Legs => Fa.Socks,
                Socket.Head => Fa.Crown, >= Socket.Ears => Fa.Gem, _ => Fa.Tshirt
            };
            Icons.Draw(draw, (min + max - Icons.Size(icon))/2, U32(Faint), icon);
        }
    }

    private void Details(Garment item)
    {
        if (ActionButton("grid", T("Wardrobe","Garderobe"), Fa.ArrowLeft)) _details = "";
        ImGui.SameLine();
        if (Button("",new(36*S,ImGui.GetFrameHeight()+4*S), item.Favorite(Prefs) ? Kind.Primary : Kind.Ghost, Fa.Star, true, "##favDetail")) _desk.Favorite(item);
        Hint(T("Toggle favorite","Favorit umschalten"));
        if (Index.IsSet(item))
        {
            ImGui.SameLine();
            if (ActionButton("viewSet", T("View set","Set ansehen"), Fa.LayerGroup)) { ResetFilters(); _set = item.Id; }
        }
        var w = Width;
        var size = new Vector2(Math.Min(w, 215*S), 218*S);
        var a = ImGui.GetCursorScreenPos();
        if(ImGui.InvisibleButton("##garmentZoom",size))ImGui.OpenPopup("##largeGarment");
        Hint(T("Click for a larger preview","Zum Vergrößern klicken"));
        Artwork(item.Key, a, a+size, 12*S);
        var screen=ImGui.GetIO().DisplaySize;
        float edge=Math.Max(128*S,Math.Min(screen.X,screen.Y)*.73f);
        ImGui.SetNextWindowSize(new Vector2(edge+36*S,edge+88*S));
        if(ImGui.BeginPopup("##largeGarment"))
        {
            try
            {
                Label(Short(item.Name,Width),Accent);
                var start=ImGui.GetCursorScreenPos();
                if(ImGui.InvisibleButton("##dismissPreview",new(edge)))ImGui.CloseCurrentPopup();
                Artwork(item.Key,start,start+new Vector2(edge),10*S);
                if(ImGui.SmallButton(T("Close","Schließen")))ImGui.CloseCurrentPopup();
            }
            finally{ImGui.EndPopup();}
        }
        if (w >= 450*S) ImGui.SameLine();
        ImGui.BeginGroup();
        Wrap(item.Name, Text);
        if (item.Author != "") Wrap(item.Author, Faint);
        Wrap(item.ShelfName + (item.Kind != "" ? " · " + item.Kind : ""), Accent);
        if (item.Suggestions.Length > 0) Wrap(string.Join(" · ",item.Suggestions), Faint);
        if(item.Colors.Length>0)
        {
            foreach(var swatch in item.Colors)
            {
                var sizeDot=new Vector2(16*S);
                var atDot=ImGui.GetCursorScreenPos()+sizeDot/2;
                ImGui.Dummy(sizeDot);
                ImGui.GetWindowDrawList().AddCircleFilled(atDot,7*S,U32(Rgb(swatch.Rgb)));
                ImGui.GetWindowDrawList().AddCircle(atDot,7*S,U32(Faint,.68f));
                ImGui.SameLine();
                ImGui.TextColored(Muted,swatch.LocalName+"  ·  "+swatch.Hex);
                Hint(T("Estimated from the garment preview. The dye in game may differ.",
                    "Aus dem Vorschaubild ermittelt. Die Färbung im Spiel kann abweichen."));
            }
        }
        if (item.Fit != FitHint.Unknown)
            Wrap(item.Fit == FitHint.Matches ? T("Body tag matches","Körper-Tag stimmt überein") :
                T("Different body tag. Inspect fit.","Anderer Körper-Tag. Prüfe die Passform."), item.Fit == FitHint.Matches ? Good : Warn);
        foreach (var slot in Slots.All(item.SlotsMask))
        {
            bool taken = _desk.Draft.Any(p => p.Slot == slot);
            var text = (taken ? T("Replace ","Ersetzen · ") : T("Add · ","Hinzufügen · ")) + Slots.Label(slot);
            if (ActionButton("route"+slot, text, taken ? Fa.ExchangeAlt : Fa.Plus, 0, true, (_desk.Locks & item.PackageMask)==0))
                if (_desk.Add(item, slot, true) == null) _details = "";
        }
        ImGui.EndGroup();
        if(item.Vision.Tags.Length!=0)Wrap(T("Visual hints · ","Bildmerkmale · ")+string.Join(" · ",item.Vision.Tags.Select(VisualSignature.Label)),Faint);
        if(ActionButton("similarItems",T("Find similar pieces","Ähnliche Teile suchen"),Fa.Images))
        { ResetFilters();_similar=item.Id;_resetScroll=true; }
        Hint(T("Orders alternatives by garment type, thumbnail palette and shape.","Sortiert nach Typ, Vorschaubildfarben und Form."));
        if(ActionButton("anchor",T("Build around this piece","Mit diesem Teil kombinieren"),Fa.Dice,0,false,
            Room.Ready && ClothingIndex.Eligible(item,Prefs,_desk.Locks,Words.Banned(Prefs.Avoid))))
        {
            _desk.Intent=_desk.Intent with {Slot=-1};
            if(_desk.Shuffle(_mixTerms,item)==null)Navigate(Section.Stylist);
        }
        Feedback(new Ensemble(item.Name,"",[new(item.Key, Slots.All(item.SlotsMask).First())]));
        ModOptions(item);
        if (Index.IsSet(item))
        {
            if (ActionButton("addSet", T("Add matching set to draft","Passendes Set hinzufügen"), Fa.LayerGroup, Width))
                if (_desk.AddSet(item,_slot)==null) _details = "";
            Hint(T("Adds the clothing from this set together. Occupied or locked slots stop the whole operation.",
                "Fügt die Kleidung des Sets zusammen hinzu. Belegte oder gesperrte Plätze verhindern den Vorgang."));
        }
        if (item.Tags.Length > 0) Wrap(string.Join(" · ", item.Tags));
        Divider();
        var block = Prefs.Excluded.Contains(item.StorageKey);
        if (ImGui.Checkbox(T("Exclude from the stylist","Für den Stylisten sperren"), ref block)) _desk.Exclude(item);
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##keywords", T("Your tags, e.g. black, formal, velvet","Deine Tags, z. B. schwarz, festlich, Samt"), ref _labels, 96))
            _desk.SetLabel(item, _labels);
        Wrap(T("The stylist uses these tags when you connect. Open More tools in Settings for versions, dyes and fit.",
            "Bei Verbindung nutzt der Stylist diese Tags. Varianten, Farben und Passform findest du in den Einstellungen unter Mehr Werkzeuge."), Faint);
    }
}
