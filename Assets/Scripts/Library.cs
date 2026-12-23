using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace MusicApp
{
    [Serializable]
    public class SongStat
    {
        public string path, title, artist;
        public double seconds;
        public int plays;
    }

    [Serializable]
    public class Stats
    {
        public double totalSeconds;
        public List<SongStat> songs = new List<SongStat>();
    }

    [Serializable]
    public class Settings
    {
        public string lastPlaylist = "";
        public string lastSong = "";
        public float lastPosition;
        public float volume = 0.8f;
        public bool shuffle;
        public string browseFolder = "";
    }

    /// <summary>Everything saved to disk: playlists (path lists only), stats and settings.</summary>
    public class Library
    {
        public static readonly string[] Extensions = { ".mp3", ".ogg", ".wav", ".aif", ".aiff" };

        public readonly string Root;
        public Stats Stats;
        public Settings Settings;

        readonly string playlistDir, statsFile, settingsFile;
        readonly Dictionary<string, SongStat> statByPath = new Dictionary<string, SongStat>();
        readonly Dictionary<string, SongInfo> infoCache = new Dictionary<string, SongInfo>();

        public Library(string root)
        {
            Root = root;
            playlistDir = Path.Combine(root, "Playlists");
            statsFile = Path.Combine(root, "stats.json");
            settingsFile = Path.Combine(root, "settings.json");
            Directory.CreateDirectory(playlistDir);

            Stats = Load<Stats>(statsFile);
            Settings = Load<Settings>(settingsFile);
            foreach (var s in Stats.songs) statByPath[s.path] = s;
        }

        public static bool IsAudio(string path)
        {
            return Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());
        }

        public SongInfo Info(string path)
        {
            SongInfo info;
            if (!infoCache.TryGetValue(path, out info))
                infoCache[path] = info = TagReader.Read(path);
            return info;
        }

        // ---- Playlists (.m3u8 = plain text, one file path per line) ----

        public List<string> PlaylistNames()
        {
            return Directory.GetFiles(playlistDir, "*.m3u8")
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        string PlaylistFile(string name) { return Path.Combine(playlistDir, name + ".m3u8"); }

        public static string CleanName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
            return name.Trim();
        }

        public List<string> LoadPlaylist(string name)
        {
            var file = PlaylistFile(name);
            if (!File.Exists(file)) return new List<string>();
            return File.ReadAllLines(file, Encoding.UTF8)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("#"))
                .ToList();
        }

        public void SavePlaylist(string name, List<string> paths)
        {
            WriteSafely(PlaylistFile(name), string.Join("\n", paths.ToArray()));
        }

        public void DeletePlaylist(string name) { File.Delete(PlaylistFile(name)); }

        // ---- Stats ----

        public SongStat StatFor(string path)
        {
            SongStat stat;
            if (!statByPath.TryGetValue(path, out stat))
            {
                var info = Info(path);
                stat = new SongStat { path = path, title = info.Title, artist = info.Artist };
                statByPath[path] = stat;
                Stats.songs.Add(stat);
            }
            return stat;
        }

        public SongStat TopSong()
        {
            SongStat best = null;
            foreach (var s in Stats.songs)
                if (best == null || s.seconds > best.seconds) best = s;
            return best;
        }

        public bool TopArtist(out string artist, out double seconds)
        {
            var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in Stats.songs)
            {
                if (string.IsNullOrEmpty(s.artist) || s.artist == TagReader.UnknownArtist) continue;
                double t;
                totals.TryGetValue(s.artist, out t);
                totals[s.artist] = t + s.seconds;
            }
            artist = null;
            seconds = 0;
            foreach (var pair in totals)
                if (pair.Value > seconds) { artist = pair.Key; seconds = pair.Value; }
            return artist != null;
        }

        public void Save()
        {
            WriteSafely(statsFile, JsonUtility.ToJson(Stats, true));
            WriteSafely(settingsFile, JsonUtility.ToJson(Settings, true));
        }

        // ---- File helpers ----

        static T Load<T>(string file) where T : class, new()
        {
            // Try the main file, then the backup left by the previous save.
            foreach (var candidate in new[] { file, file + ".bak" })
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    var data = JsonUtility.FromJson<T>(File.ReadAllText(candidate, Encoding.UTF8));
                    if (data != null) return data;
                }
                catch (Exception e) { Debug.LogWarning("Could not read " + candidate + ": " + e.Message); }
            }
            return new T();
        }

        // Write to a temp file first so a crash mid-save cannot wipe your stats.
        static void WriteSafely(string file, string text)
        {
            var temp = file + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(temp, file, file + ".bak");
            else File.Move(temp, file);
        }
    }
}
