using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private void ShowInspection(Ensemble outfit)
    {
        int matches=outfit.Pieces.Count(p=>Room.Presence(p.Slot)=="matched");
        Label(T("Models verified","Modelle bestätigt")+$"  {matches} / {outfit.Pieces.Length}",matches==outfit.Pieces.Length?Good:Muted);
        foreach(var p in outfit.Pieces)
        {
            var state=Room.Presence(p.Slot);
            if(state is "pending" or "unknown")Wrap(Slots.Label(p.Slot)+" · "+
                (state=="pending"?T("Waiting for redraw","Warte auf Aktualisierung"):T("No model reported","Kein Modell gemeldet")),Faint);
        }
        for(int i=0;i<_fixes.Length;i++)
        {
            var fix=_fixes[i];
            if(ImGui.SmallButton(T("Try ","Testen · ")+Slots.Label(fix.Slot)+" · "+Short(fix.Label,Width-130*S)+"##suggest"+i))
            { _desk.TryCorrection(outfit,fix);return; }
        }
        Divider();
        if(_desk.ScanStatus=="checking")
        {
            Label(T("Checking poses…","Prüfe Posen…"),Accent);
            if(ImGui.SmallButton(T("Cancel scan","Prüfung abbrechen")))_desk.CancelScan();
            return;
        }
        if(ImGui.SmallButton(T("Check fit across poses","Passform in Posen prüfen")) && !_desk.StartScan())
            _desk.Notice=T("No supported model. Try a top, gloves, bottoms or shoes.","Kein unterstütztes Modell. Probiere Oberteil, Handschuhe, Hose oder Schuhe.");
        Hint(T("Checks the selected equipment models against the local body. May take a minute. Does not move the character.",
            "Prüft die gewählten Modelle am lokalen Körper. Kann eine Minute dauern. Die Figur bewegt sich dabei nicht."));
        if(_desk.ScanStatus=="unavailable")Wrap(T("Scan stopped or unavailable.","Prüfung gestoppt oder nicht verfügbar."),Warn);
        if(_desk.ContactStatus is "done" or "partial")
        {
            Label(T("Forma · worn meshes","Forma · getragene Modelle"),Accent);
            foreach(var c in _desk.Contacts)
            {
                string area=c.Area switch
                {
                    "tail"=>T("Tail","Schweif"),"chest"=>T("Chest","Brust"),"thighs"=>T("Thighs","Oberschenkel"),
                    "hips"=>T("Hips","Hüfte"),_=>T("Waist","Taille")
                };
                Wrap(Slots.Label(c.Slot)+" · "+area+" · "+c.Points+T(" crossings"," Überschneidungen"),Warn);
            }
            if(_desk.ContactStatus=="partial")Wrap(T("Processing limit reached. This scan is partial.","Zeitlimit erreicht. Diese Prüfung ist unvollständig."),Warn);
            Wrap(T("Separate meshes only. Some crossings are intentional. Check from multiple angles.",
                "Nur getrennte Modelle. Manche Überschneidungen sind beabsichtigt. Prüfe mehrere Blickwinkel."),Faint);
        }
        else if(_desk.ContactStatus=="unavailable")
            Wrap(T("Live mesh scan unavailable. Wait for redraw and keep Forma open.",
                "Live-Modellprüfung nicht verfügbar. Warte auf die Aktualisierung und lasse Forma geöffnet."),Faint);
        if(_desk.Findings.Length==0)return;
        foreach(var group in _desk.Findings.GroupBy(f=>f.Slot))
        {
            int ok=group.Where(f=>f.Issue!="unavailable").Select(f=>f.Pose).Distinct().Count();
            Label(Slots.Label(group.Key)+" · "+ok+" "+T("poses","Posen"),Accent);
            if(group.Any(f=>f.Issue=="unavailable"))Wrap(T("A model or pose was unavailable.","Ein Modell oder eine Pose war nicht verfügbar."),Warn);
            foreach(var report in group.Where(f=>f.Points>0).GroupBy(f=>f.Pose))
            {
                var worst=report.MaxBy(f=>f.Mm)!;
                Wrap(Loc.T(report.Key)+" · "+string.Join(", ",report.Select(f=>f.Area).Distinct())+
                    $" · {worst.Issue} {worst.Mm:0.0} mm",Warn);
            }
            if(ok>0 && !group.Any(f=>f.Points>0))Wrap(T("No issues found in the checked meshes.","Keine Auffälligkeiten an den geprüften Modellen."),Good);
        }
        Wrap(T("Mesh estimates exclude live cloth physics. Inspect the result after redraw.",
            "Modellschätzung ohne dynamische Stoffphysik. Prüfe das Ergebnis im Spiel."),Faint);
    }
}
