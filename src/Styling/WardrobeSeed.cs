using System.Text.Json;
using System.Text.Json.Nodes;
using FormaCloset.Closet;
using FormaCloset.Core;

namespace FormaCloset.Styling;

/// <summary>One read on first run. Never import undo, outfit ownership, job links, automation or arbitrary paths.</summary>
internal static class WardrobeSeed
{
    internal static Configuration Create(string? configs, Action<string> log)
    {
        if (configs == null) return new();
        try
        {
            var path = Path.Combine(configs, "ModCloset2.json");
            var file = new FileInfo(path);
            if (!file.Exists || file.Length is <= 0 or > 16_777_216 || file.LinkTarget != null) return new();
            using var input = file.OpenRead();
            using var doc = JsonDocument.Parse(input);
            if (!doc.RootElement.TryGetProperty("Closet", out var old)) return new();
            // Dalamud writes Newtonsoft type metadata into dictionaries too. Strip it as
            // plain JSON, without instantiating any type named in the older plugin's file.
            static void Strip(JsonNode? node)
            {
                if (node is JsonArray array) foreach (var child in array) Strip(child);
                if (node is not JsonObject obj) return;
                obj.Remove("$type");
                foreach (var pair in obj) Strip(pair.Value);
            }
            T Read<T>(string name, T fallback)
            {
                if (!old.TryGetProperty(name, out var item)) return fallback;
                try
                {
                    var node = JsonNode.Parse(item.GetRawText());
                    Strip(node);
                    return node.Deserialize<T>() is { } value ? value : fallback;
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
                {
                    log($"Forma Closet skipped an incompatible shelf setting ({name}).");
                    return fallback;
                }
            }
            var data = new ClosetData
            {
                Moves = Read("Moves", new Dictionary<string, string>()),
                Hidden = Read("Hidden", new HashSet<string>()),
                Shelves = Read("Shelves", new List<UserShelf>()),
                Versions = Read("Versions", new Dictionary<string, int>()),
                FitChoices = Read("FitChoices", new Dictionary<string, Dictionary<string, List<string>>>()),
                Language = Read("Language", "") is "en" or "de" ? Read("Language", "") : "",
                PhotosOff = Read("PhotosOff", false),
                PhotoRedo = Math.Clamp(Read("PhotoRedo", 0), 0, 100000)
            };
            data.Shelves.RemoveAll(s => s?.Id == null || !Pieces.IsUser(s.Id) || string.IsNullOrWhiteSpace(s.Name) || s.Kind == null);
            foreach (var key in data.Moves.Where(k => !PartKey.TryParse(k.Key, out _) || string.IsNullOrEmpty(k.Value))
                         .Select(k => k.Key).ToArray()) data.Moves.Remove(key);
            foreach (var key in data.FitChoices.Where(k => !PartKey.TryParse(k.Key, out _) || k.Value == null ||
                         k.Value.Values.Any(v => v == null || v.Any(string.IsNullOrEmpty))).Select(k => k.Key).ToArray())
                data.FitChoices.Remove(key);
            return new Configuration { Closet = data, Studio = new StylePreferences { StartedWithShelves = true } };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            log("Forma Closet could not read the previous shelves. Starting a separate wardrobe.");
            return new();
        }
    }
}
