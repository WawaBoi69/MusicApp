using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MusicApp
{
    /// <summary>
    /// Put this on an empty GameObject. It is the only script your UI needs to talk to.
    /// Read from it and subscribe to its events in Start() or later.
    /// </summary>
    public class MusicController : MonoBehaviour
    {
        public static MusicController Instance { get; private set; }

        public event Action PlaylistsChanged; // a playlist was created or deleted
        public event Action SongsChanged;     // the viewed playlist, or its contents, changed
        public event Action TrackChanged;     // a different song became current (or none)

        Library library;
        MusicPlayer player;
        List<string> names = new List<string>();
        List<string> songs = new List<string>();
        string viewed = "", queued = "", lastTrack;

        // ---- What to show ----

        public IReadOnlyList<string> Playlists { get { return names; } }
        public string ViewedPlaylist { get { return viewed; } }
        public string PlayingPlaylist { get { return queued; } }
        public IReadOnlyList<string> Songs { get { return songs; } } // file paths in the viewed playlist
        public SongInfo Info(string path) { return library.Info(path); } // .Title and .Artist

        public string CurrentPath { get { return player.Current; } } // null when nothing is selected
        public bool IsPlaying { get { return player.Playing; } }
        public bool IsLoading { get { return player.Loading; } }
        public float Position { get { return player.Position; } } // seconds
        public float Length { get { return player.Length; } }     // seconds, 0 while loading
        public float Volume { get { return player.Volume; } }
        public bool Shuffle { get { return library.Settings.shuffle; } }
        public int PreloadedCount { get { return player.PreloadedCount(); } }

        public void EditSong(string path, string title, string artist)
        {
            library.SetInfo(path, title, artist);
            if (SongsChanged != null) SongsChanged();
        }

        // ---- Stats ----

        public double TotalHours { get { return library.Stats.totalSeconds / 3600.0; } }
        public SongStat TopSong() { return library.TopSong(); } // null until something has played
        public bool TopArtist(out string artist, out double seconds) { return library.TopArtist(out artist, out seconds); }
        public List<SongStat> RankedSongs(int count)
        {
            return library.Stats.songs.OrderByDescending(s => s.seconds).Take(count).ToList();
        }

        // ---- Playback (void methods can be picked in a Button/Slider/Toggle event) ----

        public void PlaySong(int index) // index into Songs
        {
            if (index < 0 || index >= songs.Count) return;
            queued = library.Settings.lastPlaylist = viewed;
            player.PlayQueue(songs, index);
            player.Save();
        }

        public void TogglePlay()
        {
            if (player.Current == null) PlaySong(0);
            else player.Toggle();
        }

        public void Next() { player.Next(); }
        public void Previous() { player.Previous(); }
        public void Seek(float seconds) { player.Seek(seconds); }
        public void SetVolume(float volume) { player.Volume = volume; } // 0 to 1
        public void SetShuffle(bool on) { player.SetShuffle(on); }

        // ---- Playlists ----

        public void OpenPlaylist(string name)
        {
            if (!names.Contains(name)) return;
            viewed = name;
            songs = library.LoadPlaylist(name);
            if (SongsChanged != null) SongsChanged();
        }

        /// <summary>Creates and opens a playlist. Does nothing if the name is empty or taken.</summary>
        public void CreatePlaylist(string name)
        {
            name = Library.CleanName(name);
            if (name.Length == 0 || names.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
            library.SavePlaylist(name, new List<string>());
            names = library.PlaylistNames();
            if (PlaylistsChanged != null) PlaylistsChanged();
            OpenPlaylist(name);
        }

        public void DeletePlaylist(string name)
        {
            if (!names.Contains(name)) return;
            library.DeletePlaylist(name);
            if (name == queued) { player.UpdateQueue(new List<string>()); queued = ""; }
            EnsureOnePlaylist();
            if (PlaylistsChanged != null) PlaylistsChanged();
            if (name == viewed) OpenPlaylist(names[0]);
        }

        public void AddSong(string path) { AddSongs(new[] { path }); }

        public void AddFolder(string folder) // that folder only, not subfolders
        {
            if (!Directory.Exists(folder)) return;
            AddSongs(Directory.GetFiles(folder).OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
        }

        public void AddSongs(IEnumerable<string> paths)
        {
            var have = new HashSet<string>(songs);
            bool added = false;
            foreach (var path in paths)
            {
                if (!File.Exists(path) || !Library.IsAudio(path)) continue;
                var full = Path.GetFullPath(path);
                if (have.Add(full)) { songs.Add(full); added = true; }
            }
            if (added) SaveSongs();
        }

        public void RemoveSong(int index)
        {
            if (index < 0 || index >= songs.Count) return;
            songs.RemoveAt(index);
            SaveSongs();
        }

        void SaveSongs()
        {
            library.SavePlaylist(viewed, songs);
            if (viewed == queued) player.UpdateQueue(songs);
            if (SongsChanged != null) SongsChanged();
        }

        // ---- Startup ----

        void Awake()
        {
            if (Instance != null) { Destroy(this); return; }
            Instance = this;

            Application.runInBackground = true; // keep playing when another window has focus
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            if (Resources.FindObjectsOfTypeAll<AudioListener>().Length == 0)
                gameObject.AddComponent<AudioListener>();

            library = new Library(Application.persistentDataPath);
            player = gameObject.AddComponent<MusicPlayer>();
            player.Init(library);
            EnsureOnePlaylist();

            // Reopen the last playlist you listened to, paused where you left off.
            var last = library.Settings.lastPlaylist;
            bool resume = names.Contains(last);
            viewed = resume ? last : names[0];
            songs = library.LoadPlaylist(viewed);
            if (resume && songs.Count > 0)
            {
                queued = last;
                int index = songs.IndexOf(library.Settings.lastSong);
                player.PlayQueue(songs, Mathf.Max(0, index), false,
                    index >= 0 ? library.Settings.lastPosition : 0f);
            }
        }

        void EnsureOnePlaylist()
        {
            names = library.PlaylistNames();
            if (names.Count > 0) return;
            library.SavePlaylist("My Music", new List<string>());
            names = library.PlaylistNames();
        }

        void Update()
        {
            if (player.Current == lastTrack) return;
            lastTrack = player.Current;
            if (TrackChanged != null) TrackChanged();
        }
    }
}