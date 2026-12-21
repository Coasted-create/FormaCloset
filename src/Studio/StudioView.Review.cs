using Dalamud.Bindings.ImGui;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using FormaCloset.Styling;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private void Feedback(Ensemble outfit)
    {
        if (!Prefs.LearnStyle) return;
        bool Voted(int vote) => outfit.Pieces.All(p=>Prefs.Preferences.GetValueOrDefault(p.Key.ToString())?.Vote==vote);
        var liked = Voted(1);
        var less = Voted(-1);
        if (ImGui.SmallButton((liked ? "✓ " : "") + T("Like","Gefällt mir"))) _desk.Remember(outfit,liked?0:1);
        Hint(T("Recommend these pieces more often. Click again to clear.","Empfiehl diese Teile öfter. Erneut klicken zum Entfernen."));
        ImGui.SameLine();
        if (ImGui.SmallButton((less ? "✓ " : "") + T("Less like this","Seltener"))) _desk.Remember(outfit,less?0:-1);
        Hint(T("Recommend these pieces less often. They remain available.","Empfiehl diese Teile seltener. Sie bleiben verfügbar."));
    }

    private static string RiskText(string code) => code switch
    {
        "model_tag" => T("Forma sees different body tags. Check clothing sizes and options.","Forma erkennt andere Körper-Tags. Prüfe Größen und Mod-Optionen."),
        "rig_pending" => T("The shape revision matches. Forma will check your skeleton during try-on.","Die Formversion stimmt. Forma prüft das Skelett beim Anprobieren."),
        "body_tag" => T("Body tags differ","Andere Körper-Tags"),
        "body_option" => T("Check the selected body option","Prüfe die gewählte Körperoption"),
        "base_visible" => T("Base model visible. Try another version or toggle.","Basismodell sichtbar. Prüfe Version und Optionen."),
        "other_visible" => T("Another mod is showing here","Eine andere Mod ist sichtbar"),
        "covers_slot" => T("This base also covers a slot","Dieser Gegenstand verdeckt einen Platz"),
        "package_overlap" => T("Mods may replace the same slot","Mods können denselben Platz ersetzen"),
        "hem_overlap" => T("Check for clipping at the hem","Saum auf Überschneidungen prüfen"),
        "boot_overlap" => T("Check the boot cuffs","Stiefelschaft prüfen"),
        _ => Explain(code)
    };

    private SetupSuggestion[] _fixes=[];
    private string _lastFitState="";
    private Ensemble? _inspected;
    private OutfitRisk[] _issues=[];
    private long _inspectRevision, _checkAgain;
    private void CheckOutfit(Ensemble outfit)
    {
        bool active=ReferenceEquals(_desk.PreviewSettings,outfit) && _desk.CanKeep;
        if(active && outfit.Pieces.Any(p=>Room.Mismatch(p.Slot)!=null))
            Wrap(T("A piece may be missing. Review the suggested fixes below.","Ein Teil könnte fehlen. Prüfe unten die Korrekturvorschläge."),Warn);
        if (!ImGui.CollapsingHeader(T("Check fit and conflicts","Passform und Konflikte"))) return;
        if(ActionButton("inspectOrder",T("Inspect mod priorities","Mod-Prioritäten prüfen"),Fa.LayerGroup,Width))OpenPriorities();
        var now=Environment.TickCount64;
        if (_inspectRevision!=_desk.Revision || _lastFitState!=_desk.ScanStatus || now>=_checkAgain || _inspected?.SameSetup(outfit)!=true)
        {
            _inspected=outfit;
            _inspectRevision=_desk.Revision;
            _issues=_desk.Inspect(outfit);
            _fixes=active?_desk.Corrections(outfit).Take(12).ToArray():[];
            _lastFitState=_desk.ScanStatus;
            _checkAgain=now+600;
        }
        var issues = _issues;
        if (issues.Length==0) Wrap(T("No known conflicts. Check the fit visually.","Keine bekannten Konflikte. Passform visuell prüfen."),Good);
        foreach (var item in issues)
        {
            var slots = item.Slot < 0 ? "" : Slots.Label(item.Slot) + (item.Other<0 ? "" : " / " + Slots.Label(item.Other)) + " · ";
            Wrap(slots + RiskText(item.Code),Warn);
        }
        if(active)ShowInspection(outfit);
        Wrap(T("Overlap hints use item and mod metadata. Visible slot checks arrive after the preview redraw.",
            "Hinweise basieren auf Ausrüstung und Mod-Daten. Sichtbare Plätze werden nach dem Neuzeichnen geprüft."),Faint);
    }

    private int _reportPage, _unusedPage;
    private long _unusedRevision;
    private Garment[] _unused=[];

    private void UnusedClothing()
    {
        if(!ImGui.TreeNode(T("Unused clothing","Ungenutzte Kleidung")))return;
        try
        {
            if(_unusedRevision!=_desk.Revision)
            {
                _unusedRevision=_desk.Revision;
                _unused=_desk.Unused();
            }
            Wrap(_unused.Length+" · "+T("No saved look, recorded Keep or current wear in Closet. History outside Closet is unknown.",
                "Kein gespeichertes Outfit, kein vermerktes Übernehmen und aktuell nicht getragen. Andere Nutzungen sind unbekannt."),Muted);
            var last=Math.Max(0,(_unused.Length-1)/12);
            _unusedPage=Math.Clamp(_unusedPage,0,last);
            if(last>0)
            {
                if(ImGui.SmallButton("<##unused"))_unusedPage=Math.Max(0,_unusedPage-1);
                ImGui.SameLine();ImGui.TextUnformatted($"{_unusedPage+1} / {last+1}");ImGui.SameLine();
                if(ImGui.SmallButton(">##unused"))_unusedPage=Math.Min(last,_unusedPage+1);
            }
            foreach(var item in _unused.Skip(12*_unusedPage).Take(12))
                if(ImGui.Selectable(Short(item.Name+" · "+item.ShelfName,Width-6*S)+"##unused"+item.Id))
                { Navigate(Section.Wardrobe); _details=item.Id; _labels=item.Label(Prefs); }
        }
        finally{ImGui.TreePop();}
    }

    private void WardrobeReport()
    {
        if (!ImGui.CollapsingHeader(T("Wardrobe check","Garderobenprüfung") + $" · {Index.Problems.Length + Index.Duplicates.Length}")) return;
        Wrap(T("Possible duplicates use name, maker and slot. No files are removed. Check missing base items in Penumbra.",
            "Mögliche Duplikate nach Name, Ersteller und Platz. Keine Dateien werden entfernt. Prüfe fehlende Basisgegenstände in Penumbra."), Muted);
        Label($"{Index.Duplicates.Length} " + T("duplicate groups","Duplikatgruppen") + "   ·   " +
              $"{Index.Problems.Length} " + T("items to check","zu prüfen"), Accent);
        UnusedClothing();
        var size = 20;
        var last = Math.Max(0,(Index.Problems.Length+Index.Duplicates.Length-1)/size);
        _reportPage = Math.Clamp(_reportPage,0,last);
        if (last>0)
        {
            if (ImGui.SmallButton("<##report")) _reportPage=Math.Max(0,_reportPage-1);
            ImGui.SameLine(); ImGui.TextUnformatted($"{_reportPage+1} / {last+1}"); ImGui.SameLine();
            if (ImGui.SmallButton(">##report")) _reportPage=Math.Min(last,_reportPage+1);
        }
        for (int i=_reportPage*size;i<(_reportPage+1)*size;++i)
        {
            if (i<Index.Problems.Length)
            {
                var problem=Index.Problems[i];
                var reason=problem.Reason switch
                {
                    "missing_base"=>T("Missing base item","Basisgegenstand fehlt"),
                    "detection"=>T("Detection failed","Erkennung fehlgeschlagen"),
                    _ => T("Unreadable mod","Mod nicht lesbar")
                };
                Wrap(reason + " · " + problem.Title,Warn);
            }
            else if (i-Index.Problems.Length<Index.Duplicates.Length)
            {
                var group=Index.Duplicates[i-Index.Problems.Length];
                Divider();
                Label(group[0].Author+"  ·  "+group[0].ShelfName,Faint);
                foreach(var item in group)
                    if (ImGui.Selectable(Short(item.Name,Width-6*S)+"##dup"+item.Id))
                    { Navigate(Section.Wardrobe); _details=item.Id; _labels=item.Label(Prefs); }
            }
            else break;
        }
    }
}
