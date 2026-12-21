using System.Numerics;
using FormaCloset.Core;
using FormaCloset.Fit;
using FormaCloset.Styling;

namespace FormaCloset.Closet;

public sealed partial class ClosetSession
{
    // Resolve the player's skeleton and selected settings on the framework thread.
    // The worker receives only immutable snapshots and the existing model reader.
    internal Task<PoseFinding[]>? ScanPoses(Ensemble outfit,CancellationToken token)
    {
        if(FitBody==null || FitChecker==null || !StudioMatches(outfit))return null;
        var skeleton=FitSkeleton?.Invoke();
        var current=FitPose?.Invoke();
        var poses=new List<(string Name,IReadOnlyDictionary<string,Matrix4x4>? Pose)>{("Standing",null)};
        if(current is {Count:>0})poses.Add(("Current",current.ToDictionary()));
        if(skeleton!=null)
            foreach(var (name,turns) in StandardPoses.All)poses.Add((name,StandardPoses.Make(skeleton,turns)));
        var jobs=new List<(int Slot,int Set,FitAsk Ask)>();
        foreach(var pick in outfit.Pieces)
        {
            if(!FitChecker.Takes(pick.Key.Socket) || !_byKey.TryGetValue(pick.Key,out var part) ||
                part.Mod.Facts?.Folder is not {Length:>0} folder)continue;
            var version=part.Versions.ElementAtOrDefault(StudioVersion(outfit,pick,part));
            if(version==null)continue;
            var entry=_tries.First(t=>t.Key==pick.Key && t.Hand==StudioHand(pick));
            var selected=RequestOptions(entry)??OptionsNow(pick.Key.Mod);
            jobs.Add((pick.Slot,version.SetId,new FitAsk
            {
                ModFolder=folder, Socket=pick.Key.Socket, Race=PlayerRace(),
                Options=selected.ToDictionary(k=>k.Key,k=>k.Value.ToList()),
                Body=FitBody,Strictness=Strictness()
            }));
        }
        if(jobs.Count==0)return null;
        return Task.Run(()=>
        {
            var results=new List<PoseFinding>();
            foreach(var (slot,set,ask) in jobs)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    foreach(var (pose,report) in FormaCloset.Fit.FitChecker.CheckPoses(ask,set,poses,token))
                        results.AddRange(PoseFinding.Summarize(slot,pose,report));
                }
                catch(Exception ex) when(ex is not OperationCanceledException)
                {results.Add(new(slot,"","unavailable","",0,0));}
            }
            return results.ToArray();
        },token);
    }
}
