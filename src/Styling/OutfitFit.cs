namespace FormaCloset.Styling;

// Hundredths of Forma's anatomical sliders. Explicitly bounded on both sides
// of the IPC boundary. Never used as a permanent Customize+ change.
[Serializable]
public readonly record struct OutfitFit(int Chest,int Waist,int Hips,int Thighs,int Tail)
{
    internal bool Valid=>Chest is >=-25 and <=25 && Waist is >=-25 and <=25 &&
        Hips is >=-25 and <=25 && Thighs is >=-25 and <=25 && Tail is >=-25 and <=25;
    internal object Controls=>new{chest=Chest,waist=Waist,hips=Hips,thighs=Thighs,tail=Tail};
}

internal sealed partial class OutfitDesk
{
    internal string? SetFit(Ensemble target,OutfitFit fit)
    {
        if(!fit.Valid)return Problem("invalid_fit");
        if(fit!=default && Room.Forma?.Status().Fit!=true)return Problem("fit_disabled");
        if(ReferenceEquals(target,Preview) || ReferenceEquals(target,PreviewSettings))
        {
            if(!CanKeep || PreviewSettings==null)return Problem("busy");
            return UpdatePreview(PreviewSettings with {Fit=fit});
        }
        if(ReferenceEquals(Selection,target))
        {
            Board[Selected]=target with {Fit=fit};
            ++BoardId;
            if(Source==Origin.Assistant)Source=Origin.Saved;
        }
        else if(target.Pieces.SequenceEqual(Draft))_draftBase=target with {Fit=fit};
        else return Problem("unavailable");
        Problem(null);
        Changed();
        return null;
    }
}
