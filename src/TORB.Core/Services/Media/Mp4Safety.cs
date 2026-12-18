using System.Buffers.Binary;
using System.Text;

namespace TORB;

internal static class Mp4Safety
{
    private static readonly HashSet<string> Containers = ["moov", "trak", "mdia", "minf", "dinf", "stbl", "edts", "udta", "mvex", "moof", "traf"];
    internal static void ValidateLocalPlayback(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length < 16 || file.Length > TorWebClient.MAX_VIDEO_BYTES) throw new InvalidDataException("対応するMP4動画ではありません。");
        bool hasType = false, hasMovie = false;
        Inspect(0, file.Length, 0);
        if (!hasType || !hasMovie) throw new InvalidDataException("対応するMP4動画ではありません。");
        void Inspect(long start, long end, int depth)
        {
            if (depth > 16) throw new InvalidDataException("動画の構造が複雑すぎます。");
            int count = 0;
            Span<byte> header = stackalloc byte[8];
            for (long at = start; at + 8 <= end;)
            {
                if (++count > 10000) throw new InvalidDataException("動画の構造が複雑すぎます。");
                file.Position = at;
                file.ReadExactly(header);
                long size = BinaryPrimitives.ReadUInt32BigEndian(header); int headerSize = 8;
                var type = Encoding.ASCII.GetString(header[4..]);
                if (size == 1) { file.ReadExactly(header); var large = BinaryPrimitives.ReadUInt64BigEndian(header); if (large > long.MaxValue) throw new InvalidDataException("動画の形式が不正です。"); size = (long)large; headerSize = 16; }
                if (size == 0) size = end - at;
                if (size < headerSize || size > end - at) throw new InvalidDataException("動画の形式が不正です。");
                long payload = at + headerSize, finish = at + size;
                if (type == "ftyp") hasType = true;
                if (type == "moov") hasMovie = true;
                if (type is "rdrf" or "rmra" or "rmda" or "pssh" or "sinf") throw new InvalidDataException("外部参照や保護された動画には対応していません。");
                if (type == "dref") InspectReferences(payload, finish);
                else if (type == "stsd") InspectProtection(payload, finish);
                else if (Containers.Contains(type)) Inspect(payload, finish, depth + 1);
                else if (type == "meta" && finish - payload >= 4) Inspect(payload + 4, finish, depth + 1);
                at = finish;
            }
        }
        void InspectReferences(long start, long end)
        {
            if (end - start < 8) throw new InvalidDataException("動画参照の形式が不正です。");
            file.Position = start + 4; Span<byte> header = stackalloc byte[12]; file.ReadExactly(header[..4]);
            uint entries = BinaryPrimitives.ReadUInt32BigEndian(header[..4]); long at = start + 8;
            if (entries > 100) throw new InvalidDataException("動画参照が多すぎます。");
            for (int i = 0; i < entries; i++)
            {
                if (at + 12 > end) throw new InvalidDataException("動画参照の形式が不正です。");
                file.Position = at; file.ReadExactly(header);
                uint length = BinaryPrimitives.ReadUInt32BigEndian(header[..4]);
                if (length < 12 || at + length > end || Encoding.ASCII.GetString(header[4..8]) != "url " || (BinaryPrimitives.ReadUInt32BigEndian(header[8..12]) & 1) == 0) throw new InvalidDataException("外部通信を必要とする動画は再生しません。");
                at += length;
            }
        }
        void InspectProtection(long start, long end)
        {
            if (end - start > 1024 * 1024) throw new InvalidDataException("動画の形式情報が大きすぎます。");
            file.Position = start; var bytes = new byte[(int)(end - start)]; file.ReadExactly(bytes);
            var metadata = Encoding.Latin1.GetString(bytes);
            if (new[] { "sinf", "encv", "enca", "drms", "drmi" }.Any(metadata.Contains)) throw new InvalidDataException("保護された動画には対応していません。");
        }
    }
}
