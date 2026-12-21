using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using FormaCloset.Connection;
using FormaCloset.Core;
using FormaCloset.Game;
using FormaCloset.Ui.Game;

namespace FormaCloset.Studio;

internal sealed class StudioWindow : Window, IDisposable
{
    private readonly Plugin _plugin;
    private readonly Theme _theme;
    private readonly LiveRoom _room;
    private readonly StylistLink _link;
    private readonly PictureCache _photos;
    private readonly ShotTextures _shots;
    private readonly StudioView _view;
    private readonly IPluginLog _log;
    private bool _visible;
    private bool _drawError;

    internal StudioWindow(Plugin plugin, GameState game, IUiBuilder ui, ITextureProvider textures, IPluginLog log,
        Func<int,string?> gameItem, string pluginConfigs, Action tools)
        : base("Forma Closet###FormaClosetMain",ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        _plugin = plugin;
        _log = log;
        _room = new LiveRoom(plugin,game,gameItem,pluginConfigs,ex => log.Warning(ex,"Could not index Forma Closet clothing"));
        _link = new StylistLink(_room.Desk);
        _photos = new PictureCache(textures);
        _shots = new ShotTextures(textures);
        _theme = new Theme(ui);
        _view = new StudioView(_theme,_room.Desk,_link,Picture,tools,_room.Previous)
            { Shot=_shots.Get, OpenForma=plugin.OpenFormaSetup };
        Size = new(984,796);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(720,540), MaximumSize = new(4000,3000) };
    }

    private TileImage? Picture(PartKey key)
    {
        if (_plugin.Library.Part(key) is not { } part) return null;
        var path = _plugin.Session.PictureOf(part);
        if (path == null || path == part.Mod.Picture) _plugin.Session.WantPicture(key);
        if (path == null || _photos.Get(path) is not { } picture) return null;
        return new(picture.Handle,picture.Width,picture.Height);
    }

    internal void Show(Section page)
    {
        _view.Navigate(page);
        IsOpen = true;
        BringToFront();
    }

    internal void ShowPriorities()
    {
        if(!IsOpen)Show(Section.Wardrobe);
        _view.OpenPriorities();
    }

    internal void Disconnect() => _link.Stop();
    internal void RenameHistory(string before, string after) => _room.Desk.History.Rename(before, after);

    internal void Tick()
    {
        _room.FinishKeep();
        if (!IsOpen)
        {
            if (_visible || _link.Listening) End();
            return;
        }
        _visible = true;
        if (!_room.CheckActor()){_link.Stop();_view.ClosePriorities();_view.CloseBook();}
        _room.Update();
        _link.Update();
        _shots.Retain(_view.PageShots.Length==0?_link.StudioViews:[.._link.StudioViews,.._view.PageShots]);
    }

    private (Vector2 Position,Vector2 Size)? _normal;
    private bool _maximized;
    private const ImGuiWindowFlags Expanded=ImGuiWindowFlags.NoResize|ImGuiWindowFlags.NoMove|ImGuiWindowFlags.NoSavedSettings;

    public override void PreDraw()
    {
        if(_view.FullScreen)
        {
            var viewport=ImGui.GetMainViewport();
            Flags|=Expanded;
            ImGui.SetNextWindowPos(viewport.WorkPos,ImGuiCond.Always);
            ImGui.SetNextWindowSize(viewport.WorkSize,ImGuiCond.Always);
            _maximized=true;
        }
        else if(_maximized)
        {
            _maximized=false;
            Flags&=~Expanded;
            if(_normal is { } restore)
            {
                ImGui.SetNextWindowPos(restore.Position,ImGuiCond.Always);
                ImGui.SetNextWindowSize(restore.Size,ImGuiCond.Always);
            }
        }
        _theme.Push();
    }
    public override void PostDraw() => _theme.Pop();
    public override void Draw()
    {
        try
        {
            if(!_maximized)_normal=(ImGui.GetWindowPos(),ImGui.GetWindowSize());
            _view.Draw();
            _drawError = false;
        }
        catch (Exception ex)
        {
            if (!_drawError) _log.Error(ex,"Forma Closet drawing failed");
            _drawError = true;
            _link.Stop();
            _room.Desk.Close();
            ImGui.TextUnformatted(StudioView.T("Reopen Forma Closet or use /formacloset tools.",
                "Öffne Forma Closet erneut oder nutze /formacloset tools."));
        }
        finally { _photos.EndFrame(); }
    }

    private void End()
    {
        _visible = false;
        _view.ClosePriorities();
        _view.CloseBook();
        _room.ReleaseFit();
        _link.Stop();
        _room.Desk.Close();
        _photos.Clear();
        _shots.Dispose();
    }

    public override void OnClose() => End();

    public void Dispose()
    {
        End();
        _room.Forma.End();
        _photos.Dispose();
        _theme.Dispose();
    }
}
