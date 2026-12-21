using System.Numerics;
using Dalamud.Bindings.ImGui;
using FormaCloset.Styling;
using Fa = Dalamud.Interface.FontAwesomeIcon;
using static FormaCloset.Studio.Theme;

namespace FormaCloset.Studio;

internal sealed partial class StudioView
{
    private bool _ordersOpen, _focusOrders, _preferPreview, _onlyManaged;
    private Vector2 _orderViewport;
    private Vector2 _lastSize, _lastPosition;
    private int _orderTab, _minOrder, _maxOrder, _priorityPage, _ruleMode, _ruleValue;
    private long _planExpires, _planRevision;
    private PriorityPlan? _plan;
    private Ensemble? _plannedLook, _editLook;
    private PriorityBatch? _normalization;
    private PriorityRule? _editingRule;
    private string _searchOrder="", _package="", _editKey="", _orderNote="";
    private bool _orderSuccess;
    private PriorityMod[] _searchMatches=[];
    private (ClothingIndex Index,string Text,bool Managed,long Revision)? _orderSearch;
    private static readonly string[] OrderModes=["auto","front","back","current","exact"];

    internal bool HasPriorityWindow=>_ordersOpen;
    internal bool ReviewingPriorities=>_normalization!=null;
    internal Vector2 PriorityOrigin=>_lastPosition;
    internal bool PriorityWindowFits=>Vector2.Min(_lastPosition,Vector2.Zero)==Vector2.Zero &&
        _lastPosition.X+_lastSize.X<=_orderViewport.X+1 && _lastPosition.Y+_lastSize.Y<=_orderViewport.Y+1;
    internal void OpenPriorities(int tab=0)
    {
        _ordersOpen=_focusOrders=true;
        _preferPreview=_desk.HasPreview;
        _planExpires=0;
        (_minOrder,_maxOrder)=Prefs.Priorities.Band;
        ChoosePriorityTab(tab);
    }

    private void ChoosePriorityTab(int tab)
    {
        _orderTab=tab;
        _normalization=null;
        _orderNote=_package=_editKey="";
        _priorityPage=0;
    }

    internal void ClosePriorities()
    {
        _ordersOpen=_focusOrders=false;
        _plannedLook=_editLook=null;
        _normalization=null;
        _plan=null;
        _orderSearch=null;
        _searchMatches=[];
        _searchOrder=_package=_editKey=_orderNote="";
    }

    private PriorityPlan? PlanFor(Ensemble outfit)
    {
        long now=Environment.TickCount64;
        if(_desk.Revision!=_planRevision || now>=_planExpires || _plannedLook?.SameSetup(outfit)!=true ||
            ReferenceEquals(outfit,_desk.PreviewSettings)!=ReferenceEquals(_plannedLook,_desk.PreviewSettings))
        {
            _planRevision=_desk.Revision;
            _planExpires=now+550;
            _plannedLook=outfit;
            _plan=Room.Priorities(PriorityInput.From(_desk,outfit));
        }
        return _plan;
    }

    private void PriorityWindow()
    {
        if(!_ordersOpen)return;
        var viewport=ImGui.GetMainViewport();
        var max=Vector2.Max(new Vector2(280,260),viewport.WorkSize-new Vector2(16*S));
        var size=Vector2.Min(new Vector2(710*S,626*S),max);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(new Vector2(435*S,370*S),max),max);
        if(_orderViewport!=Vector2.Zero && _orderViewport!=viewport.WorkSize)
        {
            var fit=Vector2.Min(max,_lastSize);
            var position=Vector2.Clamp(_lastPosition,Vector2.Zero,Vector2.Max(Vector2.Zero,viewport.WorkSize-fit));
            ImGui.SetNextWindowSize(fit,ImGuiCond.Always);
            ImGui.SetNextWindowPos(viewport.WorkPos+position,ImGuiCond.Always);
        }
        else
        {
            ImGui.SetNextWindowSize(size,_orderViewport==Vector2.Zero?ImGuiCond.Always:ImGuiCond.FirstUseEver);
            ImGui.SetNextWindowPos(viewport.WorkPos+(viewport.WorkSize-size)*.5f,_orderViewport==Vector2.Zero?ImGuiCond.Always:ImGuiCond.FirstUseEver);
        }
        if(_focusOrders){ImGui.SetNextWindowFocus();_focusOrders=false;}
        var drawn=ImGui.Begin(T("Forma Closet  /  Priority manager","Forma Closet  /  Prioritäten")+"###FormaClosetPriorities",
            ref _ordersOpen,ImGuiWindowFlags.NoCollapse);
        try
        {
            if(!drawn || !_ordersOpen)return;
            _orderViewport=viewport.WorkSize;
            _lastPosition=ImGui.GetWindowPos()-viewport.WorkPos;
            _lastSize=ImGui.GetWindowSize();
            var w=(Width-2*Spacing)/3;
            void Tab(int id,string label)
            {
                if(id>0)ImGui.SameLine();
                if(Button(label,new(w,ImGui.GetFrameHeight()+5*S),_orderTab==id?Kind.Primary:Kind.Secondary,
                    Fa.None,true,"##priorityTab"+id))ChoosePriorityTab(id);
                Hint(label);
            }
            Tab(0,T("Outfit","Outfit"));
            Tab(1,T("Rules & protection","Regeln & Schutz"));
            Tab(2,T("Normalize","Ordnen"));
            if(_orderNote.Length>0)Wrap(_orderNote,_orderSuccess?Good:Warn);
            if(_normalization!=null && (!ReferenceEquals(Index,_normalization.Index) || _desk.Locks!=_normalization.Locks ||
                _desk.HasPreview || Room.Trying || Room.Busy || !Room.Ready))_normalization=null;
            bool child=BeginPanel("##priorityTabBody"+_orderTab,Vector2.Zero,true);
            try
            {
                if(!child)return;
                switch(_orderTab)
                {
                    case 0: OutfitPriorities();break;
                    case 1: PriorityDefaults();break;
                    case 2: PriorityReview();break;
                }
            }
            finally{ImGui.EndChild();}
        }
        finally
        {
            ImGui.End();
            if(!_ordersOpen)ClosePriorities();
        }
    }

    private void OutfitPriorities()
    {
        var selection=Active();
        var preview=_desk.PreviewSettings;
        if(preview!=null && selection!=null && !ReferenceEquals(selection,_desk.Preview) && !selection.SameSetup(preview))
            ImGui.Checkbox(T("Inspect current try-on","Aktuelle Anprobe prüfen"),ref _preferPreview);
        var look=_preferPreview && preview!=null || ReferenceEquals(selection,_desk.Preview)?preview:selection;
        if(look==null)
        {
            _theme.HeadingText(T("No pieces selected","Keine Teile gewählt"));
            Wrap(T("Add clothing to the draft or select an outfit. You can also set rules for individual mods under Rules & protection.",
                "Füge Kleidung zum Entwurf hinzu oder wähle ein Outfit. Unter Regeln & Schutz kannst du Vorgaben für einzelne Mods festlegen."));
            if(ActionButton("browseDefaults",T("Browse clothing","Kleidung durchsuchen"),Fa.LayerGroup))ChoosePriorityTab(1);
            return;
        }
        bool live=ReferenceEquals(look,preview);
        Label((live?T("Trying on","Anprobe"):T("Plan","Plan"))+"   /   "+look.Title,Accent);
        var plan=PlanFor(look);
        if(plan==null)
        {
            Wrap(T("No current plan. Check locks, collection access, external temporary settings and missing mods.",
                "Kein aktueller Plan. Prüfe Sperren, Sammlung, fremde temporäre Einstellungen und fehlende Mods."),Warn);
            return;
        }
        var rows=plan.Rows;
        bool Check(PriorityRow r)=>r.Conflict || r.AtLimit || live && Slots.All(r.SlotsMask).Any(s=>Room.Mismatch(s)!=null);
        var conflicts=rows.Count(Check);
        Label(T("Clothing range","Kleidungsbereich")+$"  {plan.Low} – {plan.High}    ·    {rows.Length} "+
            T("mods","Mods")+$"    ·    {conflicts} "+T("to check","zu prüfen"),conflicts==0?Good:Gold);
        Wrap(T("One priority per mod, including its other slots. Save the outfit to remember rules. Keep writes the previewed values to your collection.",
            "Eine Priorität pro Mod für alle Plätze. Speichere das Outfit samt Regeln. Behalten schreibt die Werte der Anprobe in die Sammlung."),Faint);
        if(!rows.Any(r=>r.Package.Key==_package))_package=(rows.FirstOrDefault(Check)??rows[0]).Package.Key;
        Divider();
        int i=0;
        foreach(var row in rows)
        {
            var name=row.Package.Name;
            string marks=row.Protected?T("Protected","Geschützt"):row.Blocked?T("Blocked","Blockiert"):
                Check(row)?T("Check","Prüfen"):RuleName(row.Rule);
            string score=$"{row.Before.Value} → {row.Value}  ·  {marks}";
            var slots=string.Join(", ",Slots.All(row.SlotsMask).Select(Slots.Label));
            float right=Math.Min(Width*.54f,ImGui.CalcTextSize(score).X+10*S);
            float left=Math.Max(36*S,Width-right-Spacing);
            if(Button(Short(slots+"  ·  "+name,left-22*S),new(left,ImGui.GetFrameHeight()+3*S),
                row.Package.Key==_package?Kind.Primary:Kind.Secondary,Fa.None,true,"##priorityPick"+i++))
            {
                _orderNote="";
                _package=row.Package.Key;
            }
            Hint(slots+"  ·  "+name);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            Label(score,row.Blocked?Bad:Check(row)?Gold:Good);
        }
        var current=plan.For(_package)!;
        Divider();
        Label(current.Package.Name,Text);
        var key=current.Package.Key;
        if(live)ShowObserved(current);
        else ShowPredicted(current);
        if(current.Protected)
            Wrap(T("Protected. Its existing priority is preserved. End the preview to change protection.",
                "Geschützt. Die Priorität bleibt erhalten. Beende die Anprobe, um den Schutz zu ändern."),Gold);
        else
        {
            bool inherit=!look.Priorities.TryGetValue(key,out var saved);
            Label((inherit?T("Default","Vorgabe"):T("Outfit rule","Outfit-Regel"))+"  ·  "+RuleName(current.Rule)+
                (current.Before.Inherited?T("  ·  inherited collection setting","  ·  geerbte Einstellung"):""),Muted);
            RuleEditor(current.Package,look,saved,!Room.Busy && (!live || _desk.CanKeep));
        }
        if(current.Blocked)
            Wrap(T("This would overtake a protected mod. Choose a lower value or another base item before trying on.",
                "Dies würde eine geschützte Mod überholen. Wähle vor der Anprobe einen kleineren Wert oder ein anderes Basisteil."),Bad);
        else if(current.AtLimit)
            Wrap(T("Stopped at the range or protection limit. Check the base item and toggles before raising the limit.",
                "Bereichs- oder Schutzgrenze erreicht. Prüfe Basisteil und Optionen vor einer Erhöhung."),Gold);
        ShowRivals(current);
    }

    private static void ShowPredicted(PriorityRow row)
    {
        foreach(var slot in Slots.All(row.SlotsMask))
        {
            var top=row.Rivals.FirstOrDefault(r=>r.Slot==slot && r.SameModel);
            if(top==null)continue;
            int highest=Math.Max(row.Value,top.Value);
            bool tied=(row.Value==highest?1:0)+row.Rivals.Count(r=>r.Slot==slot && r.SameModel && r.Value==highest)>1;
            var winner=tied?T("Tie","Gleichstand"):highest==row.Value?row.Package.Name:top.Name;
            Label(Slots.Label(slot)+"   /   "+T("Highest on this model","Höchste am Modell")+$"  ·  {highest}  ·  "+winner,
                tied || highest!=row.Value?Gold:Good);
        }
    }

    private void ShowObserved(PriorityRow row)
    {
        foreach(var slot in Slots.All(row.SlotsMask))
        {
            string? source=Room.Observed(slot);
            var who=source==null?null:Index.Priorities.Packages.GetValueOrDefault(source)?.Name;
            var state=Room.Presence(slot);
            string message=state switch
            {
                "matched"=>T("Visible","Sichtbar")+" · "+row.Package.Name,
                "other_visible"=>T("Visible","Sichtbar")+" · "+(who??T("another mod","andere Mod")),
                "base_visible"=>T("Base item visible. Check mod toggles and variant.","Basisteil sichtbar. Prüfe Optionen und Variante."),
                "pending"=>T("Waiting for redraw…","Warte auf Neuzeichnen…"),
                _=>T("No model result yet","Kein Modellbefund")
            };
            Wrap(Slots.Label(slot)+"   /   "+message,state=="matched"?Good:state is "pending" or "unknown"?Faint:Warn);
            if(state!="other_visible")continue;
            var rival=row.Rivals.FirstOrDefault(r=>r.Slot==slot && r.Mod.Equals(source,StringComparison.OrdinalIgnoreCase));
            Wrap(rival==null || rival.Value<row.Value
                ?T("Priority alone does not explain the visible item. Check toggles and base item.",
                    "Die Priorität allein erklärt das sichtbare Teil nicht. Prüfe Optionen und Basisteil.")
                :rival.Value==row.Value
                ?T("Equal priorities. Check the base item or choose a different order.","Gleiche Priorität. Prüfe das Basisteil oder ändere die Reihenfolge.")
                :T("The visible mod has higher priority.","Die sichtbare Mod hat eine höhere Priorität."),Gold);
        }
    }

    private static void ShowRivals(PriorityRow row)
    {
        Divider();
        if(row.Rivals.Length==0)
        {
            Wrap(T("No competing clothing model found in the index.","Kein konkurrierendes Kleidungsmodell im Index gefunden."),Good);
            return;
        }
        Wrap(T("Likely order by model and slot. Enabled options decide which files actually load. Ties need a visual check.",
            "Mögliche Reihenfolge nach Modell und Platz. Aktive Optionen bestimmen die geladenen Dateien. Gleichstände im Spiel prüfen."),Faint);
        int page=0;
        foreach(var other in row.Rivals)
        {
            if(page++==10 && !ImGui.CollapsingHeader(T("More overlaps","Weitere Überschneidungen")+$"  ({row.Rivals.Length-10})"))break;
            bool tied=other.Value==row.Value;
            bool ahead=other.Value>row.Value;
            string result=tied?T("Tie","Gleichstand"):ahead?T("Above","Darüber"):T("Below","Darunter");
            var color=tied?Gold:ahead?Warn:Muted;
            Label($"{result}  ·  {other.Value}  ·  {other.Name}",color);
            var info=Slots.Label(other.Slot)+"  ·  "+(other.SameModel?T("same model set","gleicher Modellsatz"):T("possible slot overlap","mögliche Platzüberschneidung"));
            if((Slots.Bit(other.Slot)&row.SlotsMask)==0)info+=T("  ·  additional slot","  ·  zusätzlicher Platz");
            if(other.InLook)info+=T("  ·  in outfit","  ·  im Outfit");
            if(other.Protected)info+=T("  ·  protected","  ·  geschützt");
            if(other.Temporary)info+=T("  ·  temporary","  ·  vorübergehend");
            if(other.Inherited)info+=T("  ·  inherited","  ·  geerbt");
            Label(info,Faint);
        }
    }

    private static string RuleName(PriorityRule rule)=>rule.Mode switch
    {
        "front"=>T("Foreground","Vordergrund"),
        "back"=>T("Background","Hintergrund"),
        "current"=>T("Keep current","Beibehalten"),
        "exact"=>T("Exact","Exakt")+" "+rule.Value,
        _=>T("Automatic","Automatisch")
    };

    private void RuleEditor(PriorityMod mod,Ensemble? look,PriorityRule? rule,bool enabled)
    {
        if(_editKey!=mod.Key || rule!=_editingRule || (look==null)!=(_editLook==null) ||
            look!=null && _editLook?.SameSetup(look)!=true)
        {
            _editKey=mod.Key;
            _editLook=look;
            _editingRule=rule;
            var proposed=rule??Prefs.Priorities.DefaultFor(mod.Key);
            _ruleMode=Math.Max(0,Array.IndexOf(OrderModes,proposed.Mode));
            _ruleValue=proposed.Mode=="exact"?proposed.Value:Prefs.Priorities.Band.Low;
        }
        ImGui.BeginDisabled(!enabled);
        try
        {
            var modes=new[]{T("Automatic","Automatisch"),T("Foreground","Vordergrund"),T("Background","Hintergrund"),
                T("Keep current","Beibehalten"),T("Exact value","Exakter Wert")};
            ImGui.SetNextItemWidth(Math.Min(220*S,Width*.56f));
            ImGui.Combo("##priorityMode",ref _ruleMode,modes,modes.Length);
            if(_ruleMode==4)
            {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(-1);
                ImGui.InputInt("##priorityNumber",ref _ruleValue,1,10);
            }
            var next=new PriorityRule(OrderModes[_ruleMode],_ruleMode==4?_ruleValue:0);
            Wrap(next.Mode switch
            {
                "front"=>T("Prefer the upper end of the range for this mod.","Diese Mod im oberen Bereich bevorzugen."),
                "back"=>T("Move toward the bottom of the range, even if the current value is higher.",
                    "Zum unteren Bereich verschieben, auch bei höherem aktuellem Wert."),
                "current"=>T("Use the existing Penumbra priority.","Vorhandene Penumbra-Priorität verwenden."),
                "exact"=>T("Manual value from −9999 to 9999, including outside the automatic range.",
                    "Manueller Wert von −9999 bis 9999, auch außerhalb des automatischen Bereichs."),
                _=>T("Use the lowest sufficient priority and keep higher existing values.","Niedrigste ausreichende Priorität nutzen und höhere Werte behalten.")
            },next.Valid?Faint:Bad);
            var width=look==null?Width:(Width-Spacing)*.5f;
            if(ActionButton("setOrder",look==null?T("Save default","Vorgabe speichern"):T("Apply to outfit","Für Outfit übernehmen"),
                Fa.Check,width,true,next.Valid && next!=rule))
            {
                string? error=look!=null?_desk.SetPriority(look,mod.Key,next):
                    _desk.SetDefaultPriority(mod.Key,next)?null:"invalid_priority";
                OrderResult(error,look==null?T("Default saved.","Vorgabe gespeichert."):T("Outfit rule applied.","Outfit-Regel übernommen."));
            }
            if(look!=null)
            {
                ImGui.SameLine();
                if(ActionButton("resetOrder",T("Use default","Vorgabe nutzen"),Fa.History,width,false,rule!=null))
                    OrderResult(_desk.SetPriority(look,mod.Key,null),T("Default restored.","Vorgabe wiederhergestellt."));
            }
        }
        finally{ImGui.EndDisabled();}
    }

    private void OrderResult(string? error,string success)
    {
        _orderSuccess=error==null;
        _orderNote=error==null?success:Explain(error);
        _planExpires=0;
    }

    private bool PriorityWritable=>!Room.Busy && !Room.Trying && !_desk.HasPreview;
    private void PriorityDefaults()
    {
        bool writable=PriorityWritable;
        var settings=Prefs.Priorities;
        var band=settings.Band;
        _theme.HeadingText(T("Automatic clothing range","Automatischer Kleidungsbereich"));
        if(!writable)Wrap(T("Finish your try-on before changing defaults.","Beende die Anprobe vor dem Ändern der Vorgaben."),Warn);
        Wrap(T("Use at least 10 values between 0 and 9999. Saving changes future plans only.",
            "Mindestens 10 Werte zwischen 0 und 9999. Speichern ändert nur künftige Pläne."),Faint);
        ImGui.BeginDisabled(!writable);
        try
        {
            float space=(Width-Spacing)*.5f;
            ImGui.SetNextItemWidth(space);
            ImGui.InputInt("##minimumPriority",ref _minOrder,1,100);
            Hint(T("Lowest automatic value","Niedrigster automatischer Wert"));
            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputInt("##maximumPriority",ref _maxOrder,1,100);
            Hint(T("Highest automatic value","Höchster automatischer Wert"));
            if(ActionButton("saveBand",T("Save range","Bereich speichern"),Fa.Check,space,true,
                (_minOrder,_maxOrder)!=band && PrioritySettings.ValidBand(_minOrder,_maxOrder)))
                OrderResult(_desk.SetBand(_minOrder,_maxOrder)?null:"invalid_priority",T("New range saved.","Bereich gespeichert."));
            ImGui.SameLine();
            if(ActionButton("restoreBand","1000 – 1999",Fa.History,space))(_minOrder,_maxOrder)=(1000,1999);
        }
        finally{ImGui.EndDisabled();}
        Divider();
        _theme.HeadingText(T("Protect mod priorities","Mod-Prioritäten schützen"));
        Wrap(T("Body, skin, hair, mixed and unclassified mods are excluded automatically. Protect other clothing to freeze its priority. Slot locks also prevent outfit changes.",
            "Körper, Haut, Haare, gemischte und unbekannte Mods sind automatisch ausgenommen. Schütze weitere Kleidung vor Prioritätsänderungen. Platzsperren verhindern auch Outfitwechsel."),Muted);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##findPriority",T("Find a clothing mod…","Kleidungsmod suchen…"),ref _searchOrder,100);
        ImGui.Checkbox(T("Only protected mods and saved rules","Nur geschützte Mods und gespeicherte Regeln"),ref _onlyManaged);
        var query=(Index,_searchOrder,_onlyManaged,_desk.Revision);
        if(_orderSearch!=query)
        {
            if(_orderSearch?.Text!=_searchOrder || _orderSearch?.Managed!=_onlyManaged)_priorityPage=0;
            _orderSearch=query;
            _searchMatches=Index.Priorities.Packages.Values.Where(m=>m.Clothing &&
                (!_onlyManaged || settings.Protected.Contains(m.Key) || settings.Defaults.ContainsKey(m.Key)) &&
                m.Name.Contains(_searchOrder.Trim(),StringComparison.OrdinalIgnoreCase))
                .OrderBy(m=>m.Name,StringComparer.OrdinalIgnoreCase).ThenBy(m=>m.Key,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        var last=Math.Max(0,(_searchMatches.Length-1)/5);
        _priorityPage=Math.Clamp(_priorityPage,0,last);
        if(_searchMatches.Length==0){Wrap(T("No matching rules or clothing.","Keine passenden Regeln oder Kleidung."));return;}
        if(ImGui.SmallButton("<##prevRule"))_priorityPage=Math.Max(0,_priorityPage-1);
        ImGui.SameLine();
        ImGui.TextUnformatted($"{_priorityPage+1} / {last+1}   ·   {_searchMatches.Length}");
        ImGui.SameLine();
        if(ImGui.SmallButton(">##nextRule"))_priorityPage=Math.Min(last,_priorityPage+1);
        var page=_searchMatches.Skip(5*_priorityPage).Take(5).ToArray();
        if(!page.Any(m=>m.Key==_package))_package=page[0].Key;
        for(int i=0;i<page.Length;i++)
        {
            var mod=page[i];
            var status=settings.Protected.Contains(mod.Key)?T("Protected","Geschützt"):RuleName(settings.DefaultFor(mod.Key));
            if(ImGui.Selectable(Short(status+"  ·  "+mod.Name,Width-6*S)+"###manageOrder"+i,mod.Key==_package))_package=mod.Key;
            Hint(mod.Name+"  ·  "+string.Join(", ",Slots.All(mod.Mask).Select(Slots.Label)));
        }
        var selected=page.First(m=>m.Key==_package);
        Divider();
        Label(selected.Name,Accent);
        bool protect=settings.Protected.Contains(_package);
        ImGui.BeginDisabled(!writable);
        try
        {
            if(ImGui.Checkbox(T("Protect this priority","Diese Priorität schützen"),ref protect))
                OrderResult(_desk.SetProtection(_package,protect)?null:"invalid_priority",
                    protect?T("Priority protected.","Priorität geschützt."):T("Protection removed.","Schutz aufgehoben."));
        }
        finally{ImGui.EndDisabled();}
        if(!protect)RuleEditor(selected,null,settings.DefaultFor(_package),writable);
    }

    private void PriorityReview()
    {
        _theme.HeadingText(T("Normalize clothing priorities","Kleidungsprioritäten ordnen"));
        Wrap(T("Lower automatic values set by Closet while preserving the order in each slot. Protected, inherited, changed and manually assigned values stay untouched. Review up to 48 changes at a time.",
            "Senkt von Closet vergebene Werte und erhält die Reihenfolge je Platz. Geschützte, geerbte, geänderte und manuelle Werte bleiben unberührt. Prüfe bis zu 48 Änderungen auf einmal."));
        var allowed=PriorityWritable && Room.Ready && Room.Problem.Length==0;
        if(!allowed)Wrap(T("End previews and wait for the collection to be ready.","Beende die Anprobe und warte auf die Sammlung."),Warn);
        if(ActionButton("reviewBand",T("Review changes","Änderungen prüfen"),Fa.LayerGroup,Width,true,allowed))
        {
            _normalization=Room.ReviewRange();
            _orderSuccess=false;
            _orderNote=_normalization==null?Explain("unavailable"):"";
        }
        if(_normalization is not { } batch)return;
        if(batch.Changes.Length==0)
        {
            Wrap(T("Nothing to move. Only automatically assigned values tracked since 2.9 are eligible.",
                "Keine Änderungen. Nur seit 2.9 erfasste automatische Werte sind geeignet."),Good);
            return;
        }
        Divider();
        Label($"{batch.Changes.Length}  ·  "+T("Proposed changes","Vorgeschlagene Änderungen")+$"  /  {batch.Low} – {batch.High}",Accent);
        foreach(var change in batch.Changes)Label($"{change.Before} → {change.After}   ·   {change.Name}",Text);
        if(batch.Remaining>0)Wrap(T("Review again after applying for the remaining items.","Prüfe nach dem Anwenden die übrigen Teile."),Gold);
        Wrap(T("Apply writes these numbers to your active Penumbra collection. Use Undo in the footer to restore the previous priorities.",
            "Anwenden schreibt diese Werte in die aktive Penumbra-Sammlung. Mit Rückgängig in der Fußleiste stellst du die Prioritäten wieder her."),Gold);
        float w=(Width-Spacing)*.5f;
        if(ActionButton("applyBand",T("Apply changes","Anwenden"),Fa.Check,w,true,allowed))
        {
            bool success=Room.Normalize(batch);
            _normalization=null;
            OrderResult(success?null:"priority_changed",T("Priorities updated. Undo is available.","Prioritäten aktualisiert. Rückgängig ist verfügbar."));
        }
        ImGui.SameLine();
        if(ActionButton("cancelBand",T("Cancel","Abbrechen"),Fa.Times,w))_normalization=null;
    }
}
