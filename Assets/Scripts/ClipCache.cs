using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace MusicApp
{
    /// <summary>
    /// Keeps decoded audio in memory for a small window of songs. The first path in the
    /// window is the one needed right now; the rest are preloaded one at a time.
    /// </summary>
    public class ClipCache
    {
        readonly MonoBehaviour host;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly HashSet<string> loading = new HashSet<string>();
        readonly HashSet<string> failed = new HashSet<string>();
        List<string> window = new List<string>();

        public ClipCache(MonoBehaviour host) { this.host = host; }

        public AudioClip Get(string path)
        {
            AudioClip clip;
            clips.TryGetValue(path, out clip);
            return clip;
        }

        public bool Failed(string path) { return failed.Contains(path); }
        public void Retry(string path) { failed.Remove(path); }
        public int LoadedCount(IEnumerable<string> paths) { return paths.Count(clips.ContainsKey); }

        public void SetWindow(List<string> paths)
        {
            window = paths;
            var keep = new HashSet<string>(paths);
            foreach (var old in clips.Keys.Where(p => !keep.Contains(p)).ToList())
            {
                UnityEngine.Object.Destroy(clips[old]); // frees the audio memory
                clips.Remove(old);
            }
            Pump();
        }

        public void Clear()
        {
            foreach (var clip in clips.Values) UnityEngine.Object.Destroy(clip);
            clips.Clear();
            window = new List<string>();
        }

        void Pump()
        {
            for (int i = 0; i < window.Count; i++)
            {
                var path = window[i];
                if (clips.ContainsKey(path) || failed.Contains(path)) continue;
                // The current song starts at once; preloads wait their turn.
                if (i > 0 && loading.Count > 0) return;
                if (!loading.Contains(path)) host.StartCoroutine(Load(path));
                if (i > 0) return;
            }
        }

        IEnumerator Load(string path)
        {
            loading.Add(path);
            if (!File.Exists(path))
            {
                yield return null; // avoid recursing through many missing files in one frame
                Fail(path, "file not found");
                yield break;
            }

            using (var request = UnityWebRequestMultimedia.GetAudioClip(FileUrl(path), TypeOf(path)))
            {
                yield return request.SendWebRequest();

                AudioClip clip = null;
                string error = request.error;
                if (request.result == UnityWebRequest.Result.Success)
                {
                    try { clip = DownloadHandlerAudioClip.GetContent(request); }
                    catch (Exception e) { error = e.Message; }
                }

                if (clip == null || clip.length <= 0f)
                {
                    Fail(path, error ?? "could not decode");
                    yield break;
                }

                loading.Remove(path);
                // The user may have skipped far away while this was loading.
                if (window.Contains(path)) clips[path] = clip;
                else UnityEngine.Object.Destroy(clip);
            }
            Pump();
        }

        void Fail(string path, string why)
        {
            Debug.LogWarning("Could not load " + path + ": " + why);
            loading.Remove(path);
            failed.Add(path);
            Pump();
        }

        // Escape each part so names containing # % or ? still load. This is a local file, not internet.
        static string FileUrl(string path)
        {
            var parts = Path.GetFullPath(path).Replace('\\', '/').Split('/');
            for (int i = 0; i < parts.Length; i++)
                if (!(i == 0 && parts[i].EndsWith(":"))) parts[i] = Uri.EscapeDataString(parts[i]);
            var joined = string.Join("/", parts);
            if (joined.StartsWith("//")) return "file:" + joined;       // network share
            if (joined.StartsWith("/")) return "file://" + joined;      // macOS / Linux
            return "file:///" + joined;                                 // Windows drive
        }

        static AudioType TypeOf(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".mp3": return AudioType.MPEG;
                case ".ogg": return AudioType.OGGVORBIS;
                case ".wav": return AudioType.WAV;
                default: return AudioType.AIFF;
            }
        }
    }
}
