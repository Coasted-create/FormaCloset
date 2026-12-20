// Adapted for Forma Closet from Forma tests (Apache-2.0).
using System.Numerics;
using System.IO.Compression;
using System.Buffers.Binary;
using Dalamud.Bindings.ImGui;

/// <summary>Rasterizes the actual window draw list, font atlas and clip rectangles in an isolated test.</summary>
internal static unsafe class UiRenderer
{
    internal static readonly Dictionary<int, (int,int)> Dimensions = new();
    internal static void Save(ImDrawData* data, nint[] atlases, int tw, int th, string path)
    {
        int w = (int)data->DisplaySize.X, h = (int)data->DisplaySize.Y, stride = w * 3 + 1;
        var rgb = new byte[stride * h];
        static float Cross(Vector2 v, Vector2 u) => v.X * u.Y - v.Y * u.X;
        static Vector4 Color(uint c) => new(c & 255, c >> 8 & 255, c >> 16 & 255, c >> 24);
        for (int i = 0; i < data->CmdListsCount; ++i)
        {
            var list = data->CmdLists[i];
            for (int j = 0; j < list->CmdBuffer.Size; j++)
            {
                var cmd = list->CmdBuffer[j];
                var vertices = list->VtxBuffer.Data + cmd.VtxOffset;
                var indices = list->IdxBuffer.Data + cmd.IdxOffset;
                var clip = cmd.ClipRect;
                var texture = checked((int)cmd.TextureId.Handle - 1);
                var atlas = (byte*)atlases[texture];
                (tw, th) = Dimensions[texture];
                for (uint k = 0; k + 2 < cmd.ElemCount; k += 3)
                {
                    var a = vertices[indices[k]];
                    var b = vertices[indices[k + 1]];
                    var c = vertices[indices[k + 2]];
                    var lo = Vector2.Max(Vector2.Max(Vector2.Zero, new(clip.X, clip.Y)), Vector2.Min(a.Pos, Vector2.Min(b.Pos, c.Pos)));
                    var hi = Vector2.Min(Vector2.Min(new(w, h), new(clip.Z, clip.W)), Vector2.Max(a.Pos, Vector2.Max(b.Pos, c.Pos)));
                    var ba = b.Pos - a.Pos;
                    var ca = c.Pos - a.Pos;
                    var area = Cross(ba, ca);
                    if (MathF.Abs(area) < .00001f) continue;
                    var ac = Color(a.Col);
                    var bc = Color(b.Col) - ac;
                    var cc = Color(c.Col) - ac;
                    for (int y = (int)lo.Y; y < hi.Y; y++)
                        for (int x = (int)lo.X; x < hi.X; x++)
                        {
                            var rel = new Vector2(x + .5f, y + .5f) - a.Pos;
                            float u = Cross(rel, ca) / area, v = Cross(ba, rel) / area;
                            if (u < 0 || v < 0 || u + v > 1) continue;
                            var uv = a.Uv + (b.Uv - a.Uv) * u + (c.Uv - a.Uv) * v;
                            var col = ac + bc * u + cc * v;
                            var sample = atlas + 4 * (Math.Clamp((int)(uv.Y * th), 0, th - 1) * tw + Math.Clamp((int)(uv.X * tw), 0, tw - 1));
                            var alpha = col.W * sample[3] / 65025f;
                            int pos = y * stride + 1 + x * 3;
                            for (int q = 0; q < 3; q++)
                                rgb[pos + q] = (byte)Math.Clamp(rgb[pos + q] * (1 - alpha) + col[q] * sample[q] * alpha / 255f, 0, 255);
                        }
                }
            }
        }
        SaveRgb(path, w, h, rgb);
    }

    private static void SaveRgb(string path, int w, int h, byte[] rgb)
    {
        using var output = File.Create(path);
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(ReadOnlySpan<byte> tag, ReadOnlySpan<byte> body)
        {
            Span<byte> size = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(size, body.Length);
            output.Write(size);
            output.Write(tag);
            output.Write(body);
            uint crc = 0xffffffff;
            for (int i = -4; i < body.Length; i++)
            {
                crc ^= i < 0 ? tag[i + 4] : body[i];
                for (int bit = 0; bit < 8; bit++) crc = crc >> 1 ^ ((crc & 1) != 0 ? 0xedb88320u : 0);
            }
            BinaryPrimitives.WriteUInt32BigEndian(size, ~crc);
            output.Write(size);
        }
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, w);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), h);
        header[8] = 8;
        header[9] = 2;
        Chunk("IHDR"u8, header);
        using var buffer = new MemoryStream();
        using (var z = new ZLibStream(buffer, CompressionLevel.Fastest, true)) z.Write(rgb);
        Chunk("IDAT"u8, buffer.ToArray());
        Chunk("IEND"u8, []);
    }
}
