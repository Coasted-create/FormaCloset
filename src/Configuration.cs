// Modified for Forma Closet from Mod Closet 2 by Coasted-create and contributors (Apache-2.0).
using Dalamud.Configuration;
using FormaCloset.Closet;
using FormaCloset.Wear;

namespace FormaCloset;

/// <summary>
/// Forma Closet's settings (pluginConfigs/FormaCloset.json, saved through Dalamud). Only what the new closet needs; the old
/// plugin's settings file is never written. Caches live in pluginConfigs/FormaCloset/.
/// </summary>
[Serializable]
public sealed class Configuration : IPluginConfiguration, IWearSettings
{
    public int Version { get; set; } = 1;

    public Styling.StylePreferences Studio { get; set; } = new();

    /// <summary> The user's body ("Rue"); empty: the one picked in the old Mod Closet, else the body mod that is on. </summary>
    public string MyBody { get; set; } = string.Empty;

    /// <summary> Where blender.exe is, set with "/formacloset blender"; empty: looked for where Blender is usually installed. </summary>
    public string BlenderPath { get; set; } = string.Empty;

    /// <summary> Lowest priority of the temporary settings used for trying on (above any normal priority). </summary>
    public int TemporaryPriority { get; set; } = 10000;

    /// <summary> Mods put on with Keep (mod directory → what to put back on take-off). </summary>
    public Dictionary<string, WornRecord> Worn { get; set; } = new();

    /// <summary> The user's sorting, use, language and what the faces remember. </summary>
    public ClosetData Closet { get; set; } = new();
}
