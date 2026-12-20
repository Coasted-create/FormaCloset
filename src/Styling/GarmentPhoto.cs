using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using FormaCloset.Closet;
using FormaCloset.Core;

namespace FormaCloset.Styling;

/// <summary>Reconstruct a generated garment thumbnail by its hash. Never accept an assistant-provided path.</summary>
internal sealed class GarmentPhoto
{
    internal const int MaxBytes = 384 * 1024;
    private readonly string _path;
    internal string Stamp => Path.GetFileName(_path);
    private GarmentPhoto(string path) => _path = path;

    internal static GarmentPhoto? Resolve(string folder, PartKey key, PhotoStore.Entry e)
    {
        if (key.Socket is < Socket.Head or > Socket.Rings || e.Stamp.Length != 8 || !e.Stamp.All(char.IsAsciiHexDigit)
            || e.File.Length == 0 || e.Problem.Length != 0) return null;
        var hash = PhotoStore.Hash(key.ToString());
        var ext = e.File.EndsWith(".png", StringComparison.Ordinal) ? ".png" : ".jpg";
        var expected = Path.Combine(hash[..2], $"{hash}-{e.Stamp}.photo{ext}");
        if (!string.Equals(expected, e.File, StringComparison.OrdinalIgnoreCase)) return null;
        return new GarmentPhoto(Path.Combine(folder, expected));
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct FileStandardInfo { [FieldOffset(16)] internal uint NumberOfLinks; }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass,
        out FileStandardInfo info, int length);

    internal (string Type, byte[] Bytes)? Read()
    {
        try
        {
            if (!OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(_path) || !char.IsAsciiLetter(_path[0])
                || _path[1] != ':') return null;
            var file = new FileInfo(_path);
            if (!file.Exists || file.Length is < 16 or > MaxBytes || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            for (var dir = file.Directory; dir != null; dir = dir.Parent)
                if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            using var input = file.OpenRead();
            if (!GetFileInformationByHandleEx(input.SafeFileHandle, 1, out var info, 24) || info.NumberOfLinks != 1
                || input.Length is < 16 or > MaxBytes) return null;
            var bytes = new byte[input.Length];
            input.ReadExactly(bytes);
            if (bytes is [0xff, 0xd8, 0xff, .., 0xff, 0xd9]) return ("image/jpeg", bytes);
            if (bytes is [137, 80, 78, 71, 13, 10, 26, 10, .., 73, 69, 78, 68, 174, 66, 96, 130]) return ("image/png", bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return null;
    }
}
