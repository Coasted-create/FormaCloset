using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private void ModOptions(Garment item)
    {
        var groups = Room.Options(item.Key);
        var mod = item.Key.Mod;
        bool active = _desk.Preview?.Pieces.Any(p => p.Key.Mod == mod) == true;
        Divider();
        _theme.HeadingText(T("Mod options","Mod-Optionen") + $"  ·  {groups.Length}");
        if (ActionButton("penumbraMod",T("Open in Penumbra","In Penumbra öffnen"),Fa.Cog))
            _desk.Problem(Room.OpenMod(item.Key) ? null : "open_mod");
        Hint(T("Opens this mod. Changes made in Penumbra can persist outside the preview.",
            "Öffnet diese Mod. Änderungen in Penumbra können nach der Vorschau bestehen bleiben."));
        var (items, fallback) = Room.BaseItems(item.Key);
        bool exact = _desk.Preview?.Pieces.Any(p => p.Key == item.Key) == true;
        if (exact && _desk.PreviewSettings is { } look)
            PieceDyes(look,look.Pieces.First(p => p.Key == item.Key));
        if (Prefs.LearnSetups && exact && _desk.CanKeep && _desk.PreviewSettings is { } confirmed &&
            ImGui.SmallButton(T("Remember working setup","Funktionierende Auswahl merken")))
        {
            if (_desk.RememberSetup(confirmed,item.Key))
                _desk.Notice=T("Saved the base and toggles for this body.","Basis und Optionen für diesen Körper gespeichert.");
            else _desk.Problem("unavailable");
        }
        if (_desk.SetupFor(item) is { } memory)
        {
            Wrap(T("Remembered for this body","Für diesen Körper gemerkt")+$"  ·  #{memory.BaseItem}  ·  {memory.Groups.Count}",Accent);
            if(ImGui.SmallButton(T("Forget setup","Auswahl vergessen"))) _desk.ForgetSetup(item);
        }
        if (groups.Length == 0 && items.Count < 2) return;
        if (!active)
        {
            var candidate = Active();
            if (candidate == null || !candidate.Pieces.Any(p => p.Key == item.Key))
                candidate = _desk.Selection?.Pieces.Any(p => p.Key == item.Key) == true ? _desk.Selection : null;
            bool outfit = candidate != null;
            candidate ??= new(item.Name,"",[new(item.Key, Slots.All(item.SlotsMask).First())]);
            if (ActionButton("tryForOptions", outfit ? T("Try outfit to edit","Outfit anprobieren") :
                T("Try piece to edit","Teil anprobieren"),Fa.Eye,0,true,
                Room.Ready && !Room.Busy && Room.Problem == "" && (_desk.Locks & item.PackageMask) == 0))
                _desk.Try(outfit?candidate:_desk.WithDefaults(candidate));
            Wrap(T("Try on to edit these settings. This replaces any current preview.",
                "Zum Bearbeiten anprobieren. Die aktuelle Vorschau wird ersetzt."));
        }
        else Wrap(T("Shared by this mod’s pieces. Revert discards edits. Save stores them with the outfit. Keep applies them.",
            "Gilt für alle Mod-Teile. Zurück verwirft Änderungen. Speichern merkt sie. Behalten wendet sie an."),Muted);

        var edits = active ? _desk.PreviewSettings?.Options.GetValueOrDefault(mod) : null;
        bool enabled = active && _desk.CanKeep;
        ImGui.PushID(item.Id);
        ImGui.BeginDisabled(!enabled);
        try
        {
            if (items.Count > 1)
            {
                var pick = _desk.PreviewSettings?.Pieces.FirstOrDefault(p=>p.Key==item.Key);
                ulong selected = exact && pick.HasValue ? _desk.PreviewSettings!.BaseItems.GetValueOrDefault(pick.Value.Slot) : 0;
                string Name(Library.ItemChoice choice) => Words.Plain(choice.Name,120) +
                    (choice.Model == 0 ? $"  ·  #{choice.Id}" : $"  ·  {choice.SetId}-{(choice.Model >> 16) & 255}");
                var current = items.FirstOrDefault(v => v.Id == selected) ?? items[fallback];
                ImGui.Spacing();
                Label(T("Base item","Basisgegenstand"), selected == 0 ? Accent : Gold);
                ImGui.BeginDisabled(!exact);
                try
                {
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.BeginCombo("##baseItem", Short(Name(current),Width-42*S)))
                    {
                        try
                        {
                            if (ImGui.Selectable(T("Automatic","Automatisch")+"  ·  "+Name(items[fallback])+"##auto",selected==0))
                            {
                                _desk.ChangeBaseItem(item.Key,null);
                                return;
                            }
                            foreach (var choice in items)
                                if (choice.Id != 0 && ImGui.Selectable(Name(choice)+"##base"+choice.Id,choice.Id==selected))
                                {
                                    _desk.ChangeBaseItem(item.Key,choice.Id);
                                    return;
                                }
                        }
                        finally { ImGui.EndCombo(); }
                    }
                }
                finally { ImGui.EndDisabled(); }
                if (active && !exact) Wrap(T("Try this specific piece to change its base item.",
                    "Probiere dieses Teil an, um den Basisgegenstand zu ändern."));
            }
            for (int i=0; i<groups.Length; ++i)
            {
                var group = groups[i];
                ImGui.PushID(i);
                try
                {
                    ImGui.Spacing();
                    var choices = edits?.GetValueOrDefault(group.Group);
                    var currentValues = choices ?? group.On;
                    bool changed = choices!=null;
                    if (changed)
                    {
                        if (ImGui.SmallButton(T("Reset","Zurücksetzen")))
                        {
                            _desk.ChangeOption(item.Key, group.Group, null);
                            return;
                        }
                        ImGui.SameLine();
                    }
                    Label(group.Group, changed ? Gold : Accent);
                    if (!group.Multi)
                    {
                        ImGui.SetNextItemWidth(-1);
                        if (!ImGui.BeginCombo("##pick",Short(currentValues.FirstOrDefault() ?? "—",Width-42*S))) continue;
                        try
                        {
                            for (int n=0; n<group.Choices.Count; ++n)
                            {
                                string option = group.Choices[n];
                                if (ImGui.Selectable(Words.Plain(option,180)+"##pick"+n,currentValues.Contains(option)))
                                {
                                    _desk.ChangeOption(item.Key, group.Group, [option]);
                                    return;
                                }
                            }
                        }
                        finally { ImGui.EndCombo(); }
                        continue;
                    }
                    float half = (Width-Spacing)/2;
                    bool pairs = group.Choices.Count > 1 &&
                        group.Choices.All(c => ImGui.CalcTextSize(c).X+ImGui.GetFrameHeight()+12*S < half);
                    float start = ImGui.GetCursorPosX();
                    for (int n=0; n<group.Choices.Count; ++n)
                    {
                        if (pairs && n%2==1) ImGui.SameLine(start+half+Spacing);
                        string option = group.Choices[n];
                        bool on = currentValues.Contains(option);
                        var label = Short(Words.Plain(option,180), Width-ImGui.GetFrameHeight()-12*S);
                        if (ImGui.Checkbox(label+"##toggle"+n,ref on))
                        {
                            string[] values = group.Choices.Where(c => c == option ? on : currentValues.Contains(c)).ToArray();
                            _desk.ChangeOption(item.Key, group.Group, values);
                            return;
                        }
                        if (label != option) Hint(option);
                    }
                }
                finally { ImGui.PopID(); }
            }
        }
        finally { ImGui.EndDisabled(); ImGui.PopID(); }
        Divider();
    }
}
