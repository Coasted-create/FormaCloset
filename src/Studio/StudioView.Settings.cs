using System.Numerics;
using Dalamud.Bindings.ImGui;
using FormaCloset.Connection;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private void Settings()
    {
        if (_setup.ScrollTop) { ImGui.SetScrollY(0); _setup.ScrollTop = false; }
        var w = Width;
        var left = (w-Spacing)*.51f;
        bool shown = BeginPanel("##linkPanel", new(left, 0), true);
        try
        {
            if (shown)
            {
                _theme.HeadingText(T("AI stylist","KI-Stylist"));
                Wrap(T("Ask Codex or Claude in your own chat. Review their choices here.",
                    "Frage Codex oder Claude im eigenen Chat. Prüfe die Vorschläge hier."));
                _setup.Draw(_link);
                if (_link.Forma.Available) FormaSetupButton();
            }
        }
        finally { ImGui.EndChild(); }
        ImGui.SameLine();
        shown = BeginPanel("##prefs", Vector2.Zero, true);
        try
        {
            if (!shown) return;
            _theme.HeadingText(T("Style preferences","Stilwünsche"));
            Wrap(T("Shared with the assistant while connected.","Bei Verbindung für den Assistenten sichtbar."), Faint);
            var style = Prefs.Brief;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##brief",T("My style · lace, midnight blue…","Mein Stil · Spitze, Nachtblau…"),ref style,240))
            { Prefs.Brief = style; _desk.Changed(true); }
            var avoid = Prefs.Avoid;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##avoid",T("Avoid · comma-separated terms","Vermeiden · mit Komma trennen"),ref avoid,180))
            { Prefs.Avoid = avoid; if (_desk.RemotePreview) _desk.Revert(true); _desk.Changed(true); }
            Wrap(T("Avoid matches words in item names, makers and tags. Right-click a wardrobe card to add personal tags or exclude a piece.",
                "Vermeiden filtert Namen, Ersteller und Tags. Per Rechtsklick vergibst du eigene Tags oder sperrst ein Teil."), Faint);
            bool fits = Prefs.OtherFits;
            if (ImGui.Checkbox(T("Include different body tags","Andere Körper-Tags zulassen"),ref fits))
            { Prefs.OtherFits = fits; if (_desk.RemotePreview) _desk.Revert(true); _desk.Changed(true); }
            Hint(T("Fit tags are estimates. Check for clipping in-game.","Tags sind Hinweise. Prüfe die Passform im Spiel."));
            Divider();
            _theme.HeadingText(T("Mod priorities","Mod-Prioritäten"));
            if(ActionButton("prioritySettings",T("Rules & protection","Regeln & Schutz"),Fa.LayerGroup,Width))OpenPriorities(1);
            Divider();
            _theme.HeadingText(T("Style memory","Stilgedächtnis"));
            var learn = Prefs.LearnStyle;
            if (ImGui.Checkbox(T("Learn from ratings and Keeps","Bewertungen und Behalten nutzen"),ref learn))
            { Prefs.LearnStyle = learn; _desk.Changed(true); }
            Wrap(T("Stored locally. Eligible pieces get a preference hint while connected. Trying on is never a vote.",
                "Lokal gespeichert. Bei Verbindung haben passende Teile einen Stilhinweis. Anprobieren zählt nicht."), Faint);
            if (Prefs.Preferences.Count > 0 && ImGui.SmallButton(T("Clear style memory","Stilgedächtnis löschen") + $" · {Prefs.Preferences.Count}"))
                ImGui.OpenPopup("##clearStyle");
            if (ImGui.BeginPopup("##clearStyle"))
            {
                if (ImGui.Button(T("Forget ratings and wear counts","Bewertungen und Häufigkeiten vergessen")))
                { Prefs.Preferences.Clear(); _desk.Changed(true); ImGui.CloseCurrentPopup(); }
                ImGui.EndPopup();
            }
            Divider();
            bool setups=Prefs.LearnSetups;
            if(ImGui.Checkbox(T("Reuse working setups","Funktionierende Auswahlen nutzen"),ref setups))
            { Prefs.LearnSetups=setups; _desk.Changed(true); }
            Wrap(T("Applies remembered variants and toggles to new drafts and suggestions for the same body. Keep remembers confirmed choices.",
                "Nutzt Varianten und Optionen für denselben Körper in neuen Entwürfen und Vorschlägen. Behalten merkt bestätigte Einstellungen."),Faint);
            if(Prefs.Working.Count>0 && ImGui.SmallButton(T("Clear remembered setups","Gemerkte Auswahlen löschen")+$" · {Prefs.Working.Count}"))
                ImGui.OpenPopup("##clearSetups");
            if(ImGui.BeginPopup("##clearSetups"))
            {
                if(ImGui.Button(T("Forget all setups","Alle Auswahlen vergessen")))
                { Prefs.Working.Clear(); _desk.Changed(true); ImGui.CloseCurrentPopup(); }
                ImGui.EndPopup();
            }
            Divider();
            _theme.HeadingText(T("Wardrobe tools","Werkzeuge"));
            Wrap(T("Open the full closet for dyes, detailed mod options, fitting, sorting and the character overlay.",
                "Vollansicht für Farben, Mod-Optionen, Passform, Sortierung und Charakter-Overlay."));
            if (ActionButton("more",T("More tools","Mehr Werkzeuge"),Fa.Toolbox,Width,false,!_desk.HasPreview && !Room.Busy)) _openTools();
            Hint(T("Ends the assistant session. Revert your preview before switching.","Beendet die Verbindung. Beende vorher die Vorschau."));
            if (ActionButton("rescan",T("Rescan clothing","Neu einlesen"),Fa.Sync,Width,false,!_desk.HasPreview && !Room.Busy)) Room.Rescan();
            WardrobeReport();
            if (Prefs.StartedWithShelves) Wrap(T("Started with your Mod Closet 2 shelves. Both plugins save separately.",
                "Regale aus Mod Closet 2 übernommen. Beide Plugins speichern getrennt."), Faint);
            Divider();
            var accent = Rgb((uint)Prefs.Accent);
            var c = new Vector3(accent.X,accent.Y,accent.Z);
            if (ImGui.ColorEdit3(T("Accent","Akzentfarbe"),ref c,ImGuiColorEditFlags.NoInputs))
            {
                c = Vector3.Clamp(c, new(.05f), Vector3.One);
                Prefs.Accent = ((int)(c.X*255)<<16) | ((int)(c.Y*255)<<8) | (int)(c.Z*255);
                _desk.Changed(true);
            }
            ImGui.SameLine();
            if (ImGui.SmallButton(T("Reset","Zurücksetzen"))) { Prefs.Accent = 0x60DCCC; _desk.Changed(true); }
            if (ActionButton("lang",T("Deutsch","English"), Fa.ExchangeAlt)) Room.Language(T("de","en"));
        }
        finally { ImGui.EndChild(); }
    }

    private sealed class SetupPanel
    {
        public bool ScrollTop;
        internal void ShowConnection() => ScrollTop = true;
        private AssistantApp _target;
        private Task<AssistantTools>? _tools;
        private Task<AssistantLaunch>? _launch;
        private bool _approve, _showFolder;
        private static readonly string[] Apps = ["Codex","Claude Code","Claude Desktop"];

        private void Start(AssistantAction action, AssistantTools tools)
        {
            _approve = _showFolder = false;
            var target = _target;
            _launch = Task.Run(() => AssistantLaunch.Start(target, action, tools,
                "Check closet_status in Forma Closet and tell me when my wardrobe is ready. Do not preview anything yet.",
                AssistantWorkspace.Root));
        }

        internal void Draw(StylistLink link)
        {
            _tools ??= Task.Run(AssistantTools.Find);
            ImGui.TextColored(Accent, T("1   Choose your chat","1   Chat auswählen"));
            ImGui.SetNextItemWidth(-1);
            int current = (int)_target;
            if (ImGui.Combo("##assistant",ref current,Apps,Apps.Length) && _launch is not { IsCompleted:false })
            {
                _target = (AssistantApp)current;
                _launch = null;
                _showFolder = _approve = false;
            }
            if (_tools.IsCompletedSuccessfully && _tools.Result.Shell != null)
            {
                var tools = _tools.Result;
                var busy = _launch is { IsCompleted:false };
                if (_target == AssistantApp.ClaudeDesktop)
                {
                    if (!_approve)
                    {
                        if (ActionButton("configure",T("Set up Claude Desktop","Claude Desktop einrichten"),Fa.Cog,Width,false,!busy)) _approve = true;
                    }
                    else
                    {
                        Wrap(T("Add forma_closet to the Claude Desktop configuration with a backup? Other MCP entries are preserved.",
                            "forma_closet zur Claude-Desktop-Konfiguration hinzufügen? Eine Sicherung wird angelegt, andere Einträge bleiben erhalten."),Warn);
                        if (ActionButton("approve", T("Add server","Hinzufügen"), Fa.Check,0,true)) Start(AssistantAction.InstallDesktop,tools);
                        ImGui.SameLine();
                        if (ActionButton("cancel",T("Cancel","Abbrechen"),Fa.Times)) _approve=false;
                    }
                }
                else
                {
                    if (ActionButton("launch",T("Open ","Öffne ") + Apps[current],Fa.ArrowRight,Width,true,!busy)) Start(AssistantAction.Open,tools);
                }
                if (ImGui.SmallButton(T("Prepare project only","Nur Projekt vorbereiten")) && !busy) Start(AssistantAction.Manual,tools);
                if (busy) Wrap(T("Preparing local project…","Lokales Projekt wird angelegt…"));
                else if (_launch is { IsCompletedSuccessfully:true } done) Outcome(done.Result);
                else if (_launch?.IsFaulted == true) { _ = _launch.Exception; Wrap(T("Setup failed. Check folder permissions.","Einrichtung fehlgeschlagen. Prüfe die Ordnerrechte."),Bad); }
            }
            else if (_tools.IsCompleted)
            {
                _ = _tools.Exception;
                Wrap(T("PowerShell 7 is needed for the chat bridge.","Für die Chat-Verbindung wird PowerShell 7 benötigt."),Warn);
                if (ActionButton("checkPs",T("Check again","Erneut prüfen"),Fa.Sync)) _tools = null;
            }
            else Wrap(T("Checking this PC…","Prüfe diesen PC…"));
            Divider();
            ImGui.TextColored(Accent,T("2   Allow this session","2   Zugriff für diese Sitzung"));
            Wrap(T("Local MCP clients on your Windows account can read clothing names, tags, favorites, visible saved outfits and your style preferences. Your chat provider receives the results.",
                "Lokale MCP-Clients deines Windows-Kontos können Kleidungsnamen, Tags, Favoriten, sichtbare Outfits und Stilwünsche lesen. Dein Chat-Anbieter erhält die Ergebnisse."));
            if (link.Listening)
            {
                if (Button(T("Disconnect","Trennen"), new(Width,0),Kind.Danger,Fa.Unlink,true,"##disable")) link.Stop();
            }
            else if (ActionButton("enable",T("Enable stylist","Stylisten aktivieren"),Fa.Link,Width,true)) link.Start();
            if (link.Listening)
            {
                bool photos = link.AllowPhotos, preview = link.AllowPreview;
                ImGui.Checkbox(T("Share garment photos","Kleidungsfotos freigeben"),ref photos);
                Hint(T("Shares approximate preview colors and generated garment thumbnails on request. No screenshots or cover art.",
                    "Teilt geschätzte Vorschaufarben und auf Anfrage erzeugte Kleidungsfotos. Keine Screenshots oder Titelbilder."));
                ImGui.Checkbox(T("Allow temporary try-ons","Anprobieren erlauben"),ref preview);
                link.Permissions(photos,preview);
                bool suggestOrder=link.AllowPriority;
                if(ImGui.Checkbox(T("Allow priority suggestions","Prioritätsvorschläge erlauben"),ref suggestOrder))
                    link.PriorityPermission(suggestOrder);
                Hint(T("Shares clothing priorities and anonymous overlaps for proposals. The assistant can suggest automatic, foreground or background. Only you can save or apply permanent changes.",
                    "Teilt Kleidungsprioritäten und anonyme Konflikte für Vorschläge. Der Assistent kann Automatik, Vorder- oder Hintergrund vorschlagen. Nur du kannst dauerhaft speichern oder anwenden."));
                if(preview)
                {
                    int limit=link.ReviewLimit;
                    ImGui.SetNextItemWidth(Math.Min(165*S,Width*.4f));
                    if(ImGui.SliderInt(T("Live corrections","Live-Korrekturen"),ref limit,0,8,"%d",ImGuiSliderFlags.AlwaysClamp))
                        link.SetLimit(limit);
                    Wrap(T("Per chat session. Zero allows try-ons without live corrections. Review photos require separate access.",
                        "Pro Chat-Sitzung. Null erlaubt Anproben ohne Live-Korrekturen. Für Bilder ist eine separate Freigabe nötig."),Faint);
                    if(link.LiveEdits>0 && ImGui.SmallButton(T("Reset counter","Zähler zurücksetzen")+$" · {link.LiveEdits} / {limit}"))
                        link.ResetReviews();
                }
                var access=link.Forma;
                bool shapes=link.AllowShapes, views=link.AllowViews, design=link.AllowDesign;
                if (access.Available || shapes || views || design)
                {
                    Divider();
                    Label(T("Pair with Forma","Mit Forma verbinden"),Accent);
                    ImGui.Checkbox(T("Share saved shapes","Gespeicherte Formen teilen"),ref shapes);
                    Hint(T("Shares preset names and revisions and lets the stylist check fit and suggest a shape. Only Keep records wear.",
                        "Teilt Namen und Versionen der Vorlagen für Vorschläge und Passformprüfung. Erst Behalten merkt sich die Form."));
                    ImGui.Checkbox(T("Share character views","Charakteransichten teilen"),ref views);
                    Hint(T("Forma controls face, body and camera access. A crop can include nearby players or UI. Requested images go to your chat provider.",
                        "Forma steuert Gesicht, Körper und Kamera. Ausschnitte können andere Spieler oder die Oberfläche zeigen. Angefragte Bilder gehen an deinen Chat-Anbieter."));
                    ImGui.Checkbox(T("Allow character design","Charakterbearbeitung erlauben"),ref design);
                    link.ShareForma(shapes,views,design);
                    if(shapes && design)Wrap(link.CanFit
                        ?T("Outfit fit available. Only temporary adjustments are allowed.","Passform verfügbar. Nur vorübergehende Anpassungen sind erlaubt.")
                        :T("For fit changes also allow temporary fit and chat edits in Forma.",
                            "Für Passformänderungen aktiviere auch vorübergehende Anpassungen und Chat-Bearbeitung in Forma."),Muted);
                    if (shapes && !access.Shapes || views && !access.Views && !access.Face || design && !access.Edits)
                        Wrap(T("Also enable matching access in Forma. Views and edits require its live editor.",
                            "Aktiviere auch die passenden Freigaben in Forma. Ansichten und Änderungen erfordern den Live-Editor."),Gold);
                    if (views && access.Views && !access.Angles)
                        Wrap(T("Current view only. Enable camera angles in Forma for other views.",
                            "Nur die aktuelle Ansicht. Weitere Kamerawinkel kannst du in Forma aktivieren."),Faint);
                    if (views && access.Face && !access.Views)
                        Wrap(T("Face only. Enable body views in Forma to inspect clothing.",
                            "Nur Gesicht. Aktiviere Körperansichten in Forma zur Prüfung der Kleidung."),Faint);
                }
                Label(link.Connected ? $"{link.LastTool}  ·  {link.Calls}" : T("Waiting for your chat","Warte auf deinen Chat"),link.Connected ? Good : Gold);
            }
            if (link.Error != null) Wrap(link.Error == "expired" ? T("Disconnected after 30 idle minutes.","Nach 30 Minuten getrennt.") :
                T("Could not start the local connection. Close any second instance.","Verbindung fehlgeschlagen. Schließe eine zweite Instanz."),Warn);
            Wrap(T("Closing this window or 30 minutes of inactivity ends access. Only you can keep a look.",
                "Schließen oder 30 Minuten Inaktivität beendet den Zugriff. Nur du kannst ein Outfit übernehmen."), Faint);
            Divider();
            ImGui.TextColored(Accent,T("3   Ask for outfits","3   Outfit-Wünsche senden"));
            if (ActionButton("sample", T("Copy example prompt","Beispiel kopieren"),Fa.Copy,Width)) ImGui.SetClipboardText(Starter());
            Wrap(Starter(), Faint);
        }

        private void Outcome(AssistantLaunch result)
        {
            var text = result.Outcome switch
            {
                AssistantOutcome.Desktop => result.Installation switch
                {
                    DesktopInstall.Current or DesktopInstall.Installed or DesktopInstall.Updated =>
                        T("Fully quit Claude Desktop and reopen it.","Beende Claude Desktop vollständig und starte es erneut."),
                    DesktopInstall.Conflict => T("Existing forma_closet entry kept. Review it manually.","Vorhandener Eintrag bleibt erhalten. Bitte manuell prüfen."),
                    _ => T("Could not update Claude Desktop. Use the example file.","Claude Desktop konnte nicht eingerichtet werden. Nutze die Beispieldatei.")
                },
                AssistantOutcome.Chat or AssistantOutcome.Terminal => T("Review the project and allow its MCP server in your chat.",
                    "Prüfe das Projekt und erlaube den MCP-Server im Chat."),
                _ => _target == AssistantApp.ClaudeDesktop ? T("Use claude-desktop.example.json in this folder.","Nutze claude-desktop.example.json im Ordner.") :
                    T("Open this project in your chat app and approve its MCP server.","Öffne den Projektordner im Chat und erlaube den MCP-Server.")
            };
            Wrap(text, Muted);
            if (ImGui.SmallButton(T("Copy folder path","Ordnerpfad kopieren")))
            {
                ImGui.SetClipboardText(result.Project);
                _showFolder = true;
            }
            if (_showFolder) Wrap(result.Project,Faint);
        }
    }
}
