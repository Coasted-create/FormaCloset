using FormaCloset.Game;
using FormaCloset.Styling;

namespace FormaCloset.Wear;

public sealed partial class Wardrobe
{
    // Studio previews store their actual plan. Re-read state on Keep and reject
    // drift instead of silently adopting a different set of priority numbers.
    private sealed record ApprovedOrder(PriorityInput Input,PriorityPlan Plan);
    private ApprovedOrder? _order;
    internal Func<string,bool>? PriorityPinned {get;init;}
    internal Func<ClothingIndex?>? CurrentIndex {get;set;}
    internal Func<int>? LockedSlots {get;set;}
    internal PriorityPlan? PreviewOrder=>_previewActive?_order?.Plan:null;
    internal string? VisibleMod(string slot)=>_previewActive && _tryCheck==null?_previewSources.GetValueOrDefault(slot):null;
    internal PriorityState ReadPriority(string mod)
    {
        if(OthersTemporary.TryGetValue(mod,out var tmp))return new(tmp.Enabled,tmp.Priority,false,true);
        return Settings.TryGetValue(mod,out var present)?new(present.Enabled,present.Priority,present.Inherited):default;
    }

    private bool Current(PriorityInput input)=> (CurrentIndex==null || ReferenceEquals(CurrentIndex(),input.Index)) &&
        (LockedSlots==null || LockedSlots()==input.Locks);

    internal PriorityPlan? Plan(PriorityInput input)
        => Current(input) && _settingsCollection.HasValue?PriorityPlanner.Build(input,ReadPriority):null;

    private bool MatchesOrder(ApprovedOrder order,List<DressItem> wear)
    {
        if(!Current(order.Input) || order.Plan.Blocked || !PriorityRulesMatch(order.Input,wear) ||
            Plan(order.Input) is not { } current || !order.Plan.Matches(current))return false;
        return true;
    }

    private static bool PriorityRulesMatch(PriorityInput input,List<DressItem> wear)
    {
        var selected=input.Outfit.Pieces;
        if(input.ItemIds.Length!=10 || !wear.Select(w=>w.Mod).ToHashSet(StringComparer.OrdinalIgnoreCase)
            .SetEquals(selected.Select(p=>p.Key.Mod)))return false;
        foreach(var item in wear)
        {
            if(item.Under!=null || item.Customize.Count!=0)return false;
            var expected=selected.Where(p=>p.Key.Mod==item.Mod && input.ItemIds[p.Slot]!=0)
                .Select(p=>(GearSlots.Worn[p.Slot].Id,input.ItemIds[p.Slot])).ToHashSet();
            if(item.Picks.Count!=expected.Count || !expected.SetEquals(item.Picks))return false;
        }
        return true;
    }

    internal PriorityBatch? ReviewPriorities(ClothingIndex index,PrioritySettings settings,int locks)
    {
        if(Busy || _previewActive || Restoring || !_game.LoggedIn || _game.InCombatOrDuty || _game.GPosing ||
            _game.InCutscene || _game.Zoning || _game.PlayerKey() is not {Length:>0} owner ||
            CurrentIndex!=null && !ReferenceEquals(CurrentIndex(),index) || LockedSlots!=null && LockedSlots()!=locks)return null;
        RefreshSettings(force:true);
        return !_settingsKnown || !_temporaryKnown || _settingsCollection is not { } collection?null:
            PriorityNormalization.Review(index,settings,locks,collection,owner,_settings.Worn,ReadPriority);
    }

    internal bool Normalize(PriorityBatch batch,PrioritySettings settings)
    {
        if(batch.Changes.Length is <1 or >PriorityNormalization.BatchSize ||
            ReviewPriorities(batch.Index,settings,batch.Locks) is not { } review || !review.SameAs(batch) ||
            _ipc.CollectionForObject(PlayerIndex)!=batch.Collection || _game.PlayerKey()!=batch.Owner)return false;
        // This is a priority-only journal entry. Undo and partial-failure recovery
        // must not change enabled flags, options, equipment, shape or inheritance.
        var dirs=batch.Changes.Select(x=>x.Mod).ToArray();
        var entry=_journal.Begin(Guid.NewGuid(),Loc.Language=="de"?"Kleidungsprioritäten ordnen":"Normalize clothing priorities",
            batch.Collection,batch.Owner,Journal.Snapshot(Settings,dirs),null,dirs,true,
            batch.Changes.Select(c=>new ModSettingState{ModDirectory=c.Mod,HasOwn=true,Enabled=true,Priority=c.After}).ToList());
        var applied=new List<string>();
        bool ok=true;
        foreach(var change in batch.Changes)
        {
            if(_ipc.TrySetPriority(batch.Collection,change.Mod,change.After) is not (Ipc.PenumbraSuccess or Ipc.PenumbraNothingChanged))
            {ok=false;break;}
            applied.Add(change.Mod);
            _settings.Worn[change.Mod].ManagedPriority=change.After;
        }
        RefreshSettings(force:true);
        if(!ok || !_settingsKnown || !_temporaryKnown || _settingsCollection!=batch.Collection ||
            batch.Changes.Any(c=>ReadPriority(c.Mod)!=new PriorityState(true,c.After)))
        {
            var restored=_journal.UndoPriorities(entry,applied);
            RefreshSettings(force:true);
            Fail(restored ? (Loc.Language=="de"?"Prioritäten zurückgesetzt.":"The priority changes were rolled back.") :
                (Loc.Language=="de"?"Bitte Rückgängig erneut versuchen.":"Restoration incomplete. Use Undo to retry."));
            return false;
        }
        _journal.Commit(entry,Journal.Snapshot(Settings,dirs),null);
        _saveConfig();
        RedrawPlayer();
        Version++;
        return true;
    }

    private bool MayRestorePriorities(JournalEntry entry)
    {
        RefreshSettings(force:true);
        if(!_settingsKnown || !_temporaryKnown || _settingsCollection!=entry.Collection ||
            entry.Owner!=_game.PlayerKey() || entry.Before.Count==0)return false;
        var index=CurrentIndex?.Invoke();
        foreach(var before in entry.Before)
        {
            var key=before.ModDirectory;
            if(!before.HasOwn || !before.Enabled || PriorityPinned?.Invoke(key)==true ||
                !_settings.Worn.TryGetValue(key,out var record) || record.Owner!=entry.Owner || record.Collection!=entry.Collection ||
                entry.WornBefore.GetValueOrDefault(key)?.ManagedStamp!=record.ManagedStamp ||
                CurrentIndex!=null && (index?.Priorities.Packages.GetValueOrDefault(key) is not {Clothing:true} mod ||
                    mod.Stamp!=record.ManagedStamp || (mod.Mask & (LockedSlots?.Invoke()??0))!=0))return false;
            var state=ReadPriority(key);
            var expected=entry.After.FirstOrDefault(x=>x.ModDirectory==key)?.Priority;
            if(!state.Enabled || state.Inherited || state.Temporary ||
                state.Value!=before.Priority && state.Value!=expected)return false;
        }
        return true;
    }
}
