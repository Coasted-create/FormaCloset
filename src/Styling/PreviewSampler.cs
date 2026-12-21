using FormaCloset.Core;

namespace FormaCloset.Styling;

/// <summary>Gather a bounded number of photo references on the framework thread. Read only on a worker.</summary>
internal sealed class PreviewSampler
{
    private sealed record Work(Garment Item, GarmentPhoto Photo);
    private sealed record Result(Work Work, VisualSignature Vision);
    private Task<Result[]>? _job;
    private readonly Dictionary<string, VisualSignature> _cache = new(StringComparer.Ordinal);
    private ClothingIndex? _index;
    private long _nextScan;
    private int _cursor;

    internal void Update(OutfitDesk desk,Func<PartKey,GarmentPhoto?> locate)
    {
        if (!ReferenceEquals(desk.Index,_index))
        {
            _index=desk.Index;
            _cursor=0;
            _nextScan=0;
        }
        bool changed=false;
        if (_job is { } finished)
        {
            if (!finished.IsCompleted) return;
            _job=null;
            if (finished.IsFaulted) _=finished.Exception;
            else foreach(var result in finished.Result)
            {
                var item=result.Work.Item;
                if(!_index.ById.TryGetValue(item.Id,out var current) || !ReferenceEquals(current,item) ||
                    locate(item.Key)?.Stamp!=result.Work.Photo.Stamp) continue;
                if(_cache.Count>=12500) _cache.Clear();
                _cache[result.Work.Photo.Stamp]=result.Vision;
                item.Vision=result.Vision;
                item.Colors=result.Vision.Colors;
                changed=true;
            }
        }
        if(Environment.TickCount64>=_nextScan)
        {
            desk.ReadingColors=true;
            var batch=new List<Work>(20);
            int until=Math.Min(_cursor+20,_index.All.Length);
            for(;_cursor<until;_cursor++)
            {
                var item=_index.All[_cursor];
                var file=locate(item.Key);
                if(file==null)
                {
                    if(item.Colors.Length!=0 || item.Vision.Ready){item.Colors=[];item.Vision=VisualSignature.Empty;changed=true;}
                    continue;
                }
                if(_cache.TryGetValue(file.Stamp,out var cached))
                {
                    if(!ReferenceEquals(item.Vision,cached)){item.Vision=cached;item.Colors=cached.Colors;changed=true;}
                }
                else batch.Add(new(item,file));
            }
            if(batch.Count>0) _job=Task.Run(()=>Read(batch));
            if(_cursor==_index.All.Length)
            {
                _cursor=0;
                _nextScan=Environment.TickCount64+30_000;
            }
        }
        if(_job==null && _cursor==0) desk.ReadingColors=false;
        if(changed) desk.PaletteChanged();
    }

    private static Result[] Read(List<Work> batch)
    {
        var results=new List<Result>(batch.Count);
        foreach(var work in batch)
        {
            if(work.Photo.Read() is not { } photo) continue;
            results.Add(new(work,photo.Type=="image/jpeg" ? PreviewPalette.Describe(photo.Bytes) : VisualSignature.Empty));
        }
        return results.ToArray();
    }
}
