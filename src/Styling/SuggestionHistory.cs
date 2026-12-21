using System.Text.Json;
using FormaCloset.Core;

namespace FormaCloset.Styling;

// Separate from user bookmarks and the assistant-readable saved outfit list.
internal sealed class SuggestionHistory
{
    internal const int Limit = 100;
    private readonly string? _file;
    private bool _unreadable;
    internal bool Failed { get; private set; }
    internal List<SavedOutfit> Entries { get; private set; } = [];

    internal SuggestionHistory(string? file = null)
    {
        _file = file;
        if (file == null) return;
        try
        {
            var entries = JsonSerializer.Deserialize<List<SavedOutfit>>(File.ReadAllBytes(file));
            if (entries == null || entries.Any(e => Ensemble.Restore(e) == null))
                throw new JsonException();
            Entries = entries.Take(Limit).ToList();
        }
        catch (FileNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Failed = _unreadable = true;
        }
    }

    internal void Record(Ensemble[] looks,ClothingIndex? index=null)
    {
        var added = looks.Select(l => l.Save()).ToArray();
        if(index!=null)foreach(var entry in added)entry.Describe(index);
        Entries.RemoveAll(old => added.Any(n => n.Name == old.Name && n.Pieces.Count == old.Pieces.Count
            && n.Pieces.All(p => old.Pieces.GetValueOrDefault(p.Key) == p.Value)
            && (old.Priorities?.Count??0)==n.Priorities.Count
            && n.Priorities.All(r=>old.Priorities?.GetValueOrDefault(r.Key)==r.Value)));
        Entries.InsertRange(0, added);
        if (Entries.Count > Limit) Entries.RemoveRange(Limit, Entries.Count - Limit);
        Write();
    }

    internal void Remove(SavedOutfit entry)
    {
        if (Entries.Remove(entry)) Write();
    }

    internal void Rename(string before, string after)
    {
        if (new StylePreferences { Saved = Entries }.Rename(before, after)) Write();
    }

    private void Write()
    {
        if (_file == null || _unreadable) return;
        try
        {
            File.WriteAllBytes(_file + ".tmp", JsonSerializer.SerializeToUtf8Bytes(Entries));
            File.Move(_file + ".tmp", _file, true);
            Failed = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed = true;
        }
    }
}
