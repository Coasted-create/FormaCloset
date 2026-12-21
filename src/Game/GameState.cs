// Modified for Forma Closet from Mod Closet 2 by Coasted-create and contributors (Apache-2.0).
using Dalamud.Game.ClientState.Conditions;
using System.Diagnostics;
using Dalamud.Plugin.Services;
using FormaCloset.Wear;

namespace FormaCloset.Game;

/// <summary> Who the player is and whether the character can be dressed right now. Framework thread only. </summary>
public sealed class GameState : IDisposable
{
    private readonly IObjectTable _objects;
    private readonly IClientState _clientState;
    private readonly ICondition _condition;

    private readonly IDataManager? _data;
    public GameState(IObjectTable objects, IClientState clientState, ICondition condition,IDataManager? data=null)
    {
        _objects     = objects;
        _data        = data;
        _clientState = clientState;
        _condition   = condition;
        Pace         = new IpcPace(Clock);
        _clientState.TerritoryChanged += OnTerritoryChanged;
    }

    /// <summary> Seconds, rising (the stopwatch): the clock of <see cref="Pace"/> and the wardrobe's periodic reads. </summary>
    public double Clock()
        => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary> When the closet may call Penumbra and Glamourer: quiet while loading, one call per frame. Fed by <see cref="Frame"/>. </summary>
    public IpcPace Pace { get; }

    private void OnTerritoryChanged(uint _)
        => Pace.TerritoryChanged();

    /// <summary> Once per frame, first thing in the framework update: the pace learns whether the game loads. </summary>
    public void Frame(double lastFrameMs, double lastOwnMs)
        => Pace.Frame(Loading, lastFrameMs, lastOwnMs);

    /// <summary>
    /// The character is being torn down or built: a loading screen, a cutscene, or no player object. Penumbra and
    /// Glamourer answer slowly then (a GetState took 829 ms while teleporting), so the closet calls neither.
    /// </summary>
    public bool Loading
    {
        get
        {
            if (_objects.LocalPlayer is null)
                return true;
            try
            {
                return _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51]
                    || _condition[ConditionFlag.OccupiedInCutSceneEvent] || _condition[ConditionFlag.WatchingCutscene];
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary> A loading screen is up (the keys are not looked at then). </summary>
    public bool LoadingScreen
    {
        get
        {
            try
            {
                return _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51];
            }
            catch
            {
                return false;
            }
        }
    }

    // Read on the framework thread, once a second while the wardrobe is open.
    // Unknown values deliberately fail to match any specific rule.
    internal unsafe Styling.DressContext DressContext()
    {
        if(_data==null || Loading || GPosing || InCutscene || Zoning || _objects.LocalPlayer is not { } player)return default;
        try
        {
            var territory=_clientState.TerritoryType;
            var job=player.ClassJob;
            string jobName=job.ValueNullable is { } row ? row.Abbreviation.ExtractText() : "";
            string location=_data.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().TryGetRow(territory,out var zone)
                ? zone.PlaceName.ValueNullable?.Name.ExtractText() ?? "" : "";
            var weather=FFXIVClientStructs.FFXIV.Client.Game.WeatherManager.Instance();
            byte id=weather!=null ? weather->WeatherId : (byte)0;
            string sky=id!=0 && _data.GetExcelSheet<Lumina.Excel.Sheets.Weather>().TryGetRow(id,out var current)
                ? current.Name.ExtractText() : "";
            string activity=_condition[ConditionFlag.Swimming] || _condition[ConditionFlag.Diving] ? "swim" :
                _condition[ConditionFlag.Fishing] ? "fish" : _condition[ConditionFlag.Gathering] ? "gather" :
                _condition[ConditionFlag.Crafting] ? "craft" : _condition[ConditionFlag.Performing] ? "perform" :
                _condition[ConditionFlag.Mounted] ? "ride" : "roam";
            return new(job.RowId,territory,id,activity,jobName,location,sky);
        }
        catch{return default;}
    }

    public bool LoggedIn
        => _objects.LocalPlayer is not null;

    public bool GPosing
        => _clientState.IsGPosing;

    public bool InCutscene
    {
        get
        {
            try
            {
                return _condition[ConditionFlag.OccupiedInCutSceneEvent] || _condition[ConditionFlag.WatchingCutscene] || _condition[ConditionFlag.WatchingCutscene78];
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary> In combat or in a duty (the closet's photos wait then). </summary>
    public bool InCombatOrDuty
    {
        get
        {
            try
            {
                return _condition[ConditionFlag.InCombat] || _condition[ConditionFlag.BoundByDuty] || _condition[ConditionFlag.BoundByDuty56]
                 || _condition[ConditionFlag.BoundByDuty95];
            }
            catch
            {
                return true;
            }
        }
    }

    /// <summary> Which of <see cref="InCombatOrDuty"/>'s flags is up, in words ("in a duty (95)" names the game's flag). </summary>
    public string CombatOrDutyWhy()
    {
        try
        {
            if (_condition[ConditionFlag.InCombat])
                return Loc.T("in combat");
            if (_condition[ConditionFlag.BoundByDuty])
                return Loc.T("in a duty");
            if (_condition[ConditionFlag.BoundByDuty56])
                return Loc.T("in a duty") + " (56)";
            if (_condition[ConditionFlag.BoundByDuty95])
                return Loc.T("in a duty") + " (95)";
        }
        catch
        {
            // the conditions cannot be read: said as combat or a duty
        }

        return Loc.T("in combat or a duty");
    }

    /// <summary>
    /// True while the game loads the character (see <see cref="Loading"/>) and for <see cref="IpcPace.SettleSeconds"/>
    /// after (and after a territory change). As of the last <see cref="Frame"/>.
    /// </summary>
    public bool Zoning
        => Pace.Quiet;

    /// <summary> "name@world" of the player, "" when nobody is logged in. </summary>
    /// <summary> The player's game object (for reading what the game draws), 0 when there is none. </summary>
    public nint PlayerAddress
        => _objects.LocalPlayer?.Address ?? nint.Zero;

    public string PlayerKey()
        => _objects.LocalPlayer is { } p ? $"{p.Name.TextValue}@{p.HomeWorld.RowId}" : string.Empty;

    /// <summary> The player's race, gender and clan from the game's customize bytes. </summary>
    public PlayerInfo Player()
    {
        if (_objects.LocalPlayer is not { } p)
            return PlayerInfo.Nobody;
        try
        {
            return Races.PlayerFrom(p.Customize, PlayerKey());
        }
        catch
        {
            return PlayerInfo.Nobody with { Key = PlayerKey() };
        }
    }

    /// <summary> Why the character cannot be dressed now (one translated sentence), "" when it can. IPC is checked by the caller. </summary>
    public string WhyNot()
    {
        if (_objects.LocalPlayer is null)
            return Loc.T("Log in with a character first.");
        if (_clientState.IsGPosing)
            return Loc.T("Leave group pose first.");
        if (InCutscene)
            return Loc.T("Wait until the cutscene is over.");
        return string.Empty;
    }

    public void Dispose()
        => _clientState.TerritoryChanged -= OnTerritoryChanged;
}
