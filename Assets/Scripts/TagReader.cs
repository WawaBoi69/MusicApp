using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MusicApp
{
    public class SongInfo
    {
        public string Title, Artist;
    }

    /// <summary>
    /// Reads title/artist from MP3 (ID3v2, ID3v1) and OGG Vorbis comments.
    /// Falls back to a "Artist - Title.ext" file name.
    /// </summary>
    public static class TagReader
    {
        public const string UnknownArtist = "Unknown artist";

        public static SongInfo Read(string path)
        {
            var info = new SongInfo();
            try
            {
                var ext = Path.GetExtension(path).ToLowerInvariant();
                using (var stream = File.OpenRead(path))
                {
                    if (ext == ".mp3")
                    {
                        ReadId3v2(stream, info);
                        if (string.IsNullOrEmpty(info.Title) || string.IsNullOrEmpty(info.Artist))
                            ReadId3v1(stream, info);
                    }
                    else if (ext == ".ogg") ReadVorbis(stream, info);
                }
            }
            catch (Exception) { /* damaged or missing tags: use the file name */ }

            var name = Path.GetFileNameWithoutExtension(path);
            var dash = name.IndexOf(" - ", StringComparison.Ordinal);
            if (string.IsNullOrEmpty(info.Title))
                info.Title = dash > 0 ? name.Substring(dash + 3).Trim() : name;
            if (string.IsNullOrEmpty(info.Artist))
                info.Artist = dash > 0 ? name.Substring(0, dash).Trim() : UnknownArtist;
            return info;
        }

        static byte[] ReadBytes(Stream s, int count)
        {
            var data = new byte[count];
            int got = 0;
            while (got < count)
            {
                int n = s.Read(data, got, count - got);
                if (n <= 0) throw new EndOfStreamException();
                got += n;
            }
            return data;
        }

        static int SyncSafe(byte[] b, int i)
        {
            return (b[i] & 0x7f) << 21 | (b[i + 1] & 0x7f) << 14 | (b[i + 2] & 0x7f) << 7 | (b[i + 3] & 0x7f);
        }

        static int BigEndian(byte[] b, int i, int length)
        {
            int value = 0;
            for (int k = 0; k < length; k++) value = value << 8 | b[i + k];
            return value;
        }

        static void ReadId3v2(Stream s, SongInfo info)
        {
            if (s.Length < 10) return;
            var header = ReadBytes(s, 10);
            if (header[0] != 'I' || header[1] != 'D' || header[2] != '3') return;

            int version = header[3];
            int size = (int)Math.Min(SyncSafe(header, 6), s.Length - 10);
            var tag = ReadBytes(s, size);

            int pos = 0;
            if (version >= 3 && (header[5] & 0x40) != 0) // skip extended header
                pos = version == 4 ? SyncSafe(tag, 0) : BigEndian(tag, 0, 4) + 4;

            int idLength = version == 2 ? 3 : 4;
            int headerLength = version == 2 ? 6 : 10;

            while (pos >= 0 && pos + headerLength <= tag.Length && tag[pos] != 0)
            {
                var id = Encoding.ASCII.GetString(tag, pos, idLength);
                int length = version == 4 ? SyncSafe(tag, pos + 4) : BigEndian(tag, pos + idLength, version == 2 ? 3 : 4);
                pos += headerLength;
                if (length <= 0 || length > tag.Length - pos) break;

                if (id == "TIT2" || id == "TT2") info.Title = DecodeText(tag, pos, length);
                if (id == "TPE1" || id == "TP1") info.Artist = DecodeText(tag, pos, length);
                pos += length;
            }
        }

        static string DecodeText(byte[] b, int start, int length)
        {
            int encoding = b[start];
            start++;
            length--;
            string text;
            if (encoding == 1 && length >= 2)
            {
                var enc = b[start] == 0xFE ? Encoding.BigEndianUnicode : Encoding.Unicode;
                text = enc.GetString(b, start + 2, length - 2);
            }
            else if (encoding == 2) text = Encoding.BigEndianUnicode.GetString(b, start, length);
            else if (encoding == 3) text = Encoding.UTF8.GetString(b, start, length);
            else text = Encoding.GetEncoding("iso-8859-1").GetString(b, start, length);

            // v2.4 separates multiple values with a null; keep the first.
            int end = text.IndexOf('\0');
            return (end >= 0 ? text.Substring(0, end) : text).Trim();
        }

        static void ReadId3v1(Stream s, SongInfo info)
        {
            if (s.Length < 128) return;
            s.Position = s.Length - 128;
            var tag = ReadBytes(s, 128);
            if (tag[0] != 'T' || tag[1] != 'A' || tag[2] != 'G') return;
            var latin = Encoding.GetEncoding("iso-8859-1");
            if (string.IsNullOrEmpty(info.Title)) info.Title = latin.GetString(tag, 3, 30).Split('\0')[0].Trim();
            if (string.IsNullOrEmpty(info.Artist)) info.Artist = latin.GetString(tag, 33, 30).Split('\0')[0].Trim();
        }

        // The comment block is the second packet of an OGG stream and can span several pages.
        static void ReadVorbis(Stream s, SongInfo info)
        {
            var packet = new MemoryStream();
            int packetIndex = 0;
            while (packetIndex < 2 && s.Position + 27 <= s.Length)
            {
                var page = ReadBytes(s, 27);
                if (page[0] != 'O' || page[1] != 'g' || page[2] != 'g' || page[3] != 'S') return;
                var segments = ReadBytes(s, page[26]);
                foreach (var segment in segments)
                {
                    var data = ReadBytes(s, segment);
                    if (packetIndex == 1)
                    {
                        packet.Write(data, 0, data.Length);
                        if (packet.Length > 16 * 1024 * 1024) return;
                    }
                    if (segment < 255 && ++packetIndex == 2) break;
                }
            }

            var b = packet.ToArray();
            if (b.Length < 15 || b[0] != 3) return;
            int pos = 7; // 0x03 + "vorbis"
            int vendorLength = BitConverter.ToInt32(b, pos);
            pos += 4 + vendorLength;
            int count = BitConverter.ToInt32(b, pos);
            pos += 4;
            for (int i = 0; i < count && pos + 4 <= b.Length; i++)
            {
                int length = BitConverter.ToInt32(b, pos);
                pos += 4;
                if (length < 0 || length > b.Length - pos) return;
                var comment = Encoding.UTF8.GetString(b, pos, length);
                pos += length;
                int eq = comment.IndexOf('=');
                if (eq < 0) continue;
                var key = comment.Substring(0, eq).ToUpperInvariant();
                if (key == "TITLE") info.Title = comment.Substring(eq + 1).Trim();
                if (key == "ARTIST") info.Artist = comment.Substring(eq + 1).Trim();
            }
        }
    }
}
