using FormaCloset.Styling;

namespace FormaCloset.Connection;

internal sealed record StudioShot(Ensemble Outfit, string Angle, byte[] Jpeg);

internal sealed partial class StylistLink
{
    // Local, button-triggered comparisons never go into the MCP response or
    // suggestion history. No client can request/read these pinned pictures.
    private sealed record LocalShot(Ensemble Look,string Angle,string Grant,long Revision,long Expires);
    private LocalShot? _queuedShot;
    private static readonly string[] InspectionAngles=["front","left","back"];
    private Ensemble? _series;
    private int _seriesIndex;
    private long _seriesNext, _seriesRev;
    internal bool SeriesRunning=>_series!=null;

    internal void InspectAngles(Ensemble look)
    {
        if(Capturing || _relay!=null || !Forma.Angles || !Forma.Views || Forma.ViewGrant is not {Length:32} grant ||
            !_desk.CanKeep || !ReferenceEquals(_desk.PreviewSettings,look))return;
        ClearStudioViews();
        _grant=grant;
        _series=look;
        _seriesIndex=0;
        _seriesRev=_desk.Revision;
        _seriesNext=Environment.TickCount64;
    }
    private readonly List<StudioShot> _studioShots=[];
    private string? _grant;
    internal IReadOnlyList<StudioShot> StudioViews => _studioShots;
    internal bool Capturing => _series!=null || _queuedShot!=null || _relay?.Local!=null;
    internal string? StudioError { get; private set; }

    internal void ClearStudioViews()
    {
        if (_relay?.Local!=null) CancelRelay("closed");
        _queuedShot=null;
        _series=null;
        _studioShots.Clear();
        _grant=null;
        StudioError=null;
    }

    private bool ValidLocal(LocalShot request) =>
        _desk.Revision==request.Revision && ReferenceEquals(request.Look,_desk.PreviewSettings) && _desk.CanKeep &&
        request.Expires>=Environment.TickCount64 && Forma.Views && Forma.ViewGrant==request.Grant;

    internal void PinStudioView(Ensemble look,string angle)
    {
        if (_relay!=null || Capturing || !_desk.CanKeep || !ReferenceEquals(look,_desk.PreviewSettings) ||
            !Forma.Views || Forma.ViewGrant is not {Length:32} grant || angle!="current" && !Forma.Angles ||
            angle is not ("current" or "front" or "frontleft" or "left" or "back" or "right"))
        { StudioError="unavailable"; return; }
        if (_grant!=grant) ClearStudioViews();
        _grant=grant;
        StudioError=null;
        _queuedShot=new(look,angle,grant,_desk.Revision,Environment.TickCount64+11000);
    }

    private void StudioTick()
    {
        if (_grant!=null && (!Forma.Views || Forma.ViewGrant!=_grant || !_desk.Room.Ready))
        { ClearStudioViews(); return; }
        if(_series!=null)
        {
            if(StudioError!=null || !Forma.Angles || _desk.Revision!=_seriesRev ||
                !ReferenceEquals(_desk.PreviewSettings,_series) || !_desk.CanKeep)
            {
                if(_relay?.Local!=null)CancelRelay("view_or_wardrobe_changed");
                _series=null;_queuedShot=null;
                StudioError??="view_or_wardrobe_changed";
                return;
            }
            if(_relay!=null || Environment.TickCount64<_seriesNext)return;
            _queuedShot=new(_series,InspectionAngles[_seriesIndex],_grant!,_seriesRev,Environment.TickCount64+11000);
        }
        if (_queuedShot is not { } shot) return;
        _queuedShot=null;
        if (_relay!=null || !ValidLocal(shot) || _desk.Room.Forma is not { } bridge)
        { StudioError="view_or_wardrobe_changed"; return; }
        var relay = new Relay(bridge,shot.Revision,shot.Angle){Local=shot};
        if (!relay.Send(new{op="status"})) { StudioError="camera_unavailable"; return; }
        _relay=relay;
    }

    private void RememberView(LocalShot request,byte[] image)
    {
        if (image is not [255,216,255,..,255,217] || image.Length>180000 || !ValidLocal(request) ||
            _desk.Room.Forma?.Status(true).ViewGrant!=request.Grant)
            throw new InvalidDataException();
        var index=_studioShots.FindIndex(v=>v.Angle==request.Angle && v.Outfit.SameSetup(request.Look));
        var shot=new StudioShot(request.Look,request.Angle,image);
        if (index<0)
        {
            if (_studioShots.Count==3) _studioShots.RemoveAt(0);
            _studioShots.Add(shot);
        }
        else _studioShots[index]=shot;
        if(_series!=null)
        {
            if(++_seriesIndex>=InspectionAngles.Length)_series=null;
            else _seriesNext=Environment.TickCount64+2100;
        }
    }
}
