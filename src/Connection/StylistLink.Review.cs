using System.Text.Json;
using FormaCloset.Styling;

namespace FormaCloset.Connection;

internal sealed partial class StylistLink
{
    // One session-wide live correction budget. New cards, new boards, toggling
    // permissions and re-previewing a look must never refill the budget.
    private sealed record Observation(Ensemble Look,long Revision,string Grant,string Token,long Until,string[] Angles);
    private Observation? _viewed;
    private Ensemble? _awaitingReview;
    private readonly List<string> _observations=[];
    internal IReadOnlyList<string> Observations=>_observations;
    internal int ReviewLimit=>Math.Clamp(Prefs.ReviewLimit,0,8);
    internal int LiveEdits { get; private set; }
    internal bool CanFit=>AllowShapes && AllowDesign && Forma.Fit && Forma.Edits;
    internal void SetLimit(int count)
    {
        if(count==ReviewLimit || count is <0 or >8)return;
        Prefs.ReviewLimit=count;
        _desk.Changed(true);
    }

    internal void ResetReviews()
    {
        ClearEvidence();
        LiveEdits=0;
    }
    private void ClearEvidence()
    {
        _awaitingReview=null;
        _viewed=null;
        _observations.Clear();
    }

    private bool Fresh(Ensemble? look)=>_viewed is { } view && ReferenceEquals(view.Look,look) &&
        view.Revision==_desk.Revision && view.Until>=Environment.TickCount64 && AllowPreview &&
        AllowViews && Forma.Views && Forma.ViewGrant==view.Grant && _desk.CanKeep && _desk.RemotePreview &&
        ReferenceEquals(look,_desk.Preview) && CurrentBoard && _desk.Board.Contains(look);

    private void Viewed(string angle)
    {
        if(!AllowViews || !AllowPreview || !CurrentBoard || !_desk.RemotePreview || !_desk.CanKeep ||
            _desk.Preview is not { } look || !_desk.Board.Contains(look) || Forma.ViewGrant is not {Length:32} grant)return;
        var angles=Fresh(look)?_viewed!.Angles:[];
        _viewed=new(look,_desk.Revision,grant,Guid.NewGuid().ToString("N"),Environment.TickCount64+120000,
            angles.Append(angle).Distinct().ToArray());
        if(ReferenceEquals(_awaitingReview,look))_awaitingReview=null;
    }

    private object ReviewState(Ensemble? look)
    {
        bool fresh=Fresh(look);
        return new
        {
            used=LiveEdits,limit=ReviewLimit,remaining=Math.Max(0,ReviewLimit-LiveEdits),
            needsView=look!=null && ReferenceEquals(_awaitingReview,look) && !fresh,
            view=fresh?_viewed!.Token:null,angles=fresh?_viewed!.Angles:[],
            observation=AllowViews && Forma.Views && ReferenceEquals(look,_desk.Preview)?_observations.LastOrDefault():null
        };
    }

    private string? Dressing(JsonElement data,ref Ensemble next)
    {
        if ((next.Shape!=null || data.TryGetProperty("shape",out _)) && (!AllowShapes || !Forma.Shapes))
            return "shapes_disabled";
        if (data.TryGetProperty("shape",out _))
        {
            var id=Read(data,"shape",32);
            if(id=="none")
            {
                if(data.TryGetProperty("shapeRevision",out _))return "stale_shape";
                next=next with {Shape=null};
            }
            else
            {
                var revision=Int(data,"shapeRevision",1,int.MaxValue);
                if(_desk.Room.Forma!.Catalog().FirstOrDefault(s=>s.Id.ToString("N")==id && s.Revision==revision) is not { } link)
                    return "stale_shape";
                next=next with {Shape=link};
            }
        }
        else if(data.TryGetProperty("shapeRevision",out _))return "stale_shape";
        if(next.Fit!=default && !CanFit)return "fit_disabled";
        if(data.TryGetProperty("fit",out var fit))
        {
            if(!CanFit)return "fit_disabled";
            Only(fit,"chest","waist","hips","thighs","tail");
            if(!fit.EnumerateObject().Any())return "invalid_fit";
            int ReadControl(string name,int current)=>fit.TryGetProperty(name,out _)?Int(fit,name,-25,25):current;
            var old=next.Fit;
            next=next with {Fit=new(ReadControl("chest",old.Chest),ReadControl("waist",old.Waist),
                ReadControl("hips",old.Hips),ReadControl("thighs",old.Thighs),ReadControl("tail",old.Tail))};
        }
        if(data.TryGetProperty("angle",out _))
        {
            string angle=Read(data,"angle",12);
            if(!Lookbook.Angle(angle))return "invalid_angle";
            next=next with {Angle=angle};
        }
        return null;
    }
}
