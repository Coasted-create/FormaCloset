using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using FormaCloset.Connection;

namespace FormaCloset.Studio;

// Only the three pinned comparisons and one open lookbook page retain textures.
// Late completions must release their resources even if the window closed.
internal sealed class ShotTextures(ITextureProvider provider) : IDisposable
{
    private sealed record Entry(CancellationTokenSource Life,Task<IDalamudTextureWrap> Texture);
    private readonly Dictionary<StudioShot,Entry> _entries = new();

    internal TileImage? Get(StudioShot shot)
    {
        if (!_entries.TryGetValue(shot,out var existing))
        {
            var life=new CancellationTokenSource();
            Task<IDalamudTextureWrap> load;
            try { load=provider.CreateFromImageAsync(shot.Jpeg,"FormaCloset.Studio",life.Token); }
            catch (Exception ex) { load=Task.FromException<IDalamudTextureWrap>(ex); }
            _entries[shot]=existing=new(life,load);
        }
        if (existing.Texture.IsFaulted) { _=existing.Texture.Exception; return default(TileImage); }
        if (existing.Texture.IsCanceled) return default(TileImage);
        if (!existing.Texture.IsCompletedSuccessfully) return null;
        var image=existing.Texture.Result;
        return new(image.Handle,image.Width,image.Height);
    }

    internal void Retain(IReadOnlyList<StudioShot> visible)
    {
        if (_entries.Count==0) return;
        foreach (var shot in _entries.Keys.Where(k=>!visible.Contains(k)).ToArray())
        {
            var entry=_entries[shot];
            _entries.Remove(shot);
            entry.Life.Cancel();
            entry.Life.Dispose();
            _=entry.Texture.ContinueWith(t=>
            {
                if (t.IsCompletedSuccessfully) t.Result.Dispose();
                else if (t.IsFaulted) _=t.Exception;
            },CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        }
    }

    public void Dispose()=>Retain([]);
}
