using FormaCloset.Styling;

namespace FormaCloset.Connection;

internal sealed partial class StylistLink
{
    internal bool AllowPriority {get;private set;}

    internal void PriorityPermission(bool enabled)
    {
        if(!Listening || enabled==AllowPriority)return;
        AllowPriority=enabled;
        if(!enabled && _desk.RemotePreview && _desk.PreviewSettings?.Priorities.Count>0)
            _desk.Revert(true);
        _desk.Changed();
    }

    private bool MaySuggestPriority(Ensemble outfit,string mod) =>
        AllowPriority && !Prefs.Priorities.Protected.Contains(mod) &&
        !Prefs.Priorities.DefaultFor(mod).Fixed && outfit.Priorities.GetValueOrDefault(mod)?.Fixed!=true &&
        Index.Priorities.Packages.TryGetValue(mod,out var package) && package.Clothing && (package.Mask&_desk.Locks)==0;

    // Never serialize the plan itself. It includes local keys and other mods
    // that may be protected, excluded, locked or outside the wardrobe.
    private object? PriorityReport(Ensemble outfit,bool trying)
    {
        if(!AllowPriority || _desk.Room.Priorities(PriorityInput.From(_desk,outfit)) is not { } plan)return null;
        string? Shown(int slot)
        {
            if(!trying || _desk.Room.Observed(slot) is not { } source)return null;
            foreach(var pick in outfit.Pieces)
                if(pick.Key.Mod.Equals(source,StringComparison.OrdinalIgnoreCase))return Slots.Names[pick.Slot];
            return "external";
        }
        return new
        {
            low=plan.Low, high=plan.High, blocked=plan.Blocked,
            mods=plan.Rows.Select(row=>
            {
                bool allowed=MaySuggestPriority(outfit,row.Package.Key);
                var slots=Slots.All(row.SlotsMask).ToArray();
                var baseMissing=trying && slots.Any(s=>_desk.Room.Presence(s)=="base_visible");
                var mismatch=trying && slots.Any(s=>_desk.Room.Presence(s)=="other_visible");
                var suggestion=baseMissing?"check_version_or_toggles":
                    !allowed && (mismatch || row.Conflict)?"change_base":
                    row.Tip??(mismatch?"check_version_or_toggles":null);
                return new
                {
                    slots=slots.Select(s=>Slots.Names[s]),mode=row.Rule.Mode,
                    current=row.Before.Value, proposed=row.Value, canSuggest=allowed,
                    protectedPriority=row.Protected, limited=row.AtLimit, conflict=row.Conflict,
                    blocked=row.Blocked, suggestion,
                    evidence=slots.Select(s=>new {slot=Slots.Names[s],visibleFrom=Shown(s),
                        sameModel=row.Rivals.Any(r=>r.Slot==s && r.SameModel),
                        potentialOverlaps=row.Rivals.Count(r=>r.Slot==s),
                        higher=row.Rivals.Any(r=>r.Slot==s && r.Value>row.Value),
                        tied=row.Rivals.Any(r=>r.Slot==s && r.Value==row.Value),
                        protectedOverlap=row.Rivals.Any(r=>r.Slot==s && r.Protected)})
                };
            })
        };
    }
}
