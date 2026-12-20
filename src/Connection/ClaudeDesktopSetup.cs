// Modified for Forma Closet from Forma (Apache-2.0).
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;

namespace FormaCloset.Connection;

internal enum DesktopInstall { Installed, Updated, Current, Conflict, Invalid, Failed }

internal static class ClaudeDesktopSetup
{
    internal static string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Claude", "claude_desktop_config.json");

    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };
    private static readonly UTF8Encoding Utf8 = new(false, true);

    // Reparse points and NTFS hard links are distinct. Inspect the opened config before copying any bytes.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct FileStandardInfo { [FieldOffset(16)] internal uint NumberOfLinks; }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass,
        out FileStandardInfo info, int size);

    // Called only on an explicit install request. Keep the process-wide settings outside the workspace.
    internal static DesktopInstall Install(string configPath, string project, string shell)
    {
        try
        {
            if (!Local(configPath) || !Local(project) || !Local(shell) || !File.Exists(shell) ||
                !Path.GetFileName(shell).Equals("pwsh.exe", StringComparison.OrdinalIgnoreCase) ||
                !PlainPath(configPath) || !Generated(project, shell) || !ScriptsMatch(project))
                return DesktopInstall.Invalid;

            var example = JsonNode.Parse(AssistantWorkspace.DesktopConfig(project, shell))!;
            var entry = example["mcpServers"]!["forma_closet"]!.DeepClone();
            string folder = Path.GetDirectoryName(configPath)!;
            Directory.CreateDirectory(folder);
            if (!PlainPath(configPath)) return DesktopInstall.Invalid;

            // Deny in-place writers while parsing. File.Replace needs delete sharing.
            using var input = File.Exists(configPath)
                ? new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null;
            byte[] original = [];
            JsonObject config = new();
            if (input != null)
            {
                if (!GetFileInformationByHandleEx(input.SafeFileHandle, 1, out var info, Marshal.SizeOf<FileStandardInfo>()))
                    return DesktopInstall.Failed;
                if (info.NumberOfLinks != 1 || input.Length is 0 or > 8 * 1024 * 1024) return DesktopInstall.Invalid;
                original = new byte[input.Length];
                input.ReadExactly(original);
                string json = Utf8.GetString(original);
                if (json.StartsWith('\uFEFF')) json = json[1..];
                if (JsonNode.Parse(json, documentOptions: Strict) is not JsonObject root) return DesktopInstall.Invalid;
                config = root;
            }

            if (Ambiguous(config, "mcpServers")) return DesktopInstall.Invalid;
            if (!config.ContainsKey("mcpServers")) config.Add("mcpServers", new JsonObject());
            if (config["mcpServers"] is not JsonObject servers || Ambiguous(servers, "forma_closet"))
                return DesktopInstall.Invalid;
            bool updating = servers.ContainsKey("forma_closet");
            if (updating)
            {
                if (JsonNode.DeepEquals(servers["forma_closet"], entry)) return DesktopInstall.Current;
                if (!Previous(servers["forma_closet"], project)) return DesktopInstall.Conflict;
            }
            servers["forma_closet"] = entry;

            string next = config.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            string unique = configPath + ".forma-closet-" + Guid.NewGuid().ToString("N");
            string temp = unique + ".tmp", backup = unique + ".bak";
            bool created = false;
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    output.Write(Utf8.GetBytes(next));
                    output.Flush(true);
                }
                if (!PlainPath(configPath)) return DesktopInstall.Invalid;
                if (input == null) File.Move(temp, configPath);
                else
                {
                    if (File.Exists(backup) || !PlainPath(backup) || !Matches(configPath, original))
                        return DesktopInstall.Conflict;
                    File.Replace(temp, configPath, backup);
                }
                return updating ? DesktopInstall.Updated : DesktopInstall.Installed;
            }
            finally { if (created && File.Exists(temp) && PlainPath(temp)) File.Delete(temp); }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or InvalidDataException)
        { return DesktopInstall.Invalid; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        { return DesktopInstall.Failed; }
    }

    private static bool Local(string path) => Path.IsPathFullyQualified(path) && char.IsAsciiLetter(path[0]) &&
        path[1] == ':' && !path.AsSpan(2).Contains(':') && Path.GetFullPath(path) == path;

    private static bool PlainPath(string path)
    {
        for (string? p = path; p != null; p = Path.GetDirectoryName(p))
        {
            try { if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return false; }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return true;
    }

    private static bool Matches(string path, byte[] bytes) => PlainPath(path) && File.Exists(path) &&
        new FileInfo(path).Length == bytes.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);

    private static bool ScriptsMatch(string project)
    {
        foreach (var name in new[] { "ClosetChat.ps1", "ClosetMcp.ps1" })
        {
            using var resource = typeof(AssistantWorkspace).Assembly.GetManifestResourceStream("FormaCloset.Assistant." + name);
            if (resource == null) return false;
            using var buffer = new MemoryStream();
            resource.CopyTo(buffer);
            if (!Matches(Path.Combine(project, "tools", name), buffer.ToArray())) return false;
        }
        return true;
    }

    private static bool Ambiguous(JsonObject obj, string name) =>
        obj.Any(p => p.Key != name && p.Key.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static bool Generated(string project, string shell)
    {
        var parts = Path.GetFileName(project).Split('-');
        return parts.Length is 2 or 3 && parts[0] == "ClaudeDesktop" &&
            Version.TryParse(parts[1], out var version) && version.Build >= 0 && version.Revision < 0 &&
            (parts.Length == 2 || int.TryParse(parts[2], out var n) && n is >= 2 and <= 100) &&
            Matches(Path.Combine(project, "claude-desktop.example.json"), Utf8.GetBytes(AssistantWorkspace.DesktopConfig(project, shell)));
    }

    // A name or script suffix alone is never sufficient evidence of ownership.
    private static bool Previous(JsonNode? existing, string project)
    {
        if (existing is not JsonObject old || old["command"] is not JsonValue cmd ||
            !cmd.TryGetValue<string>(out var shell) || !Local(shell) ||
            !Path.GetFileName(shell).Equals("pwsh.exe", StringComparison.OrdinalIgnoreCase) ||
            old["args"] is not JsonArray { Count: 5 } args || args[4] is not JsonValue file ||
            !file.TryGetValue<string>(out var script) || !Local(script) ||
            Path.GetDirectoryName(script) is not { } tools || Path.GetDirectoryName(tools) is not { } previous ||
            Path.GetDirectoryName(previous) != Path.GetDirectoryName(project) || !Generated(previous, shell)) return false;
        var expected = JsonNode.Parse(AssistantWorkspace.DesktopConfig(previous, shell))!;
        return JsonNode.DeepEquals(existing, expected["mcpServers"]!["forma_closet"]);
    }
}
