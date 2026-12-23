using System.Collections.Generic;
using UnityEngine;

namespace MusicApp
{
    /// <summary>Play queue, playback controls and listening-time tracking.</summary>
    public class MusicPlayer : MonoBehaviour
    {
        const int PreloadAhead = 5;

        public Library Library { get; private set; }
        public bool Playing { get; private set; }
        public float Position { get; private set; }

        AudioSource source;
        ClipCache cache;
        List<string> queue = new List<string>();
        List<int> order = new List<int>(); // play order as indexes into queue
        int at = -1;                       // position inside order
        bool started;                      // current clip has been handed to the AudioSource
        float startAt;
        double lastTick, listenedThisPlay;
        float saveTimer;
        bool countedPlay, deviceChanged;
        int failuresInRow;

        public string Current { get { return at >= 0 && at < order.Count ? queue[order[at]] : null; } }
        public float Length { get { return started && source.clip != null ? source.clip.length : 0f; } }
        public bool Loading { get { return Current != null && !started; } }

        public void Init(Library library)
        {
            Library = library;
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.volume = library.Settings.volume;
            cache = new ClipCache(this);
            lastTick = Time.realtimeSinceStartupAsDouble;
            AudioSettings.OnAudioConfigurationChanged += OnAudioChanged;
        }

        void OnDestroy() { AudioSettings.OnAudioConfigurationChanged -= OnAudioChanged; }

        // Unplugging headphones etc. resets Unity's audio; reload so we don't skip the song.
        void OnAudioChanged(bool deviceWasChanged) { deviceChanged |= deviceWasChanged; }

        public float Volume
        {
            get { return source.volume; }
            set { source.volume = Library.Settings.volume = Mathf.Clamp01(value); }
        }

        public void PlayQueue(List<string> paths, int index, bool autoplay = true, float position = 0f)
        {
            if (paths.Count == 0) return;
            queue = new List<string>(paths);
            index = Mathf.Clamp(index, 0, queue.Count - 1);
            BuildOrder(index);
            failuresInRow = 0;
            cache.Retry(queue[index]);
            Begin(position, autoplay);
            // autoplay is only off when restoring the last song at startup: don't count that as a play.
            if (!autoplay) countedPlay = true;
        }

        /// <summary>Call after editing the playlist that is currently queued.</summary>
        public void UpdateQueue(List<string> paths)
        {
            var current = Current;
            if (current == null) return;
            int oldIndex = order[at];
            queue = new List<string>(paths);
            if (queue.Count == 0) { Stop(); return; }

            int index = queue.IndexOf(current);
            if (index >= 0) { BuildOrder(index); RefreshWindow(); }
            else // the current song was removed: move to the one that took its place
            {
                BuildOrder(oldIndex % queue.Count);
                Begin(0f, Playing);
            }
        }

        public void SetShuffle(bool on)
        {
            Library.Settings.shuffle = on;
            if (Current == null) return;
            BuildOrder(order[at]);
            RefreshWindow();
        }

        void BuildOrder(int currentIndex)
        {
            order = new List<int>(queue.Count);
            for (int i = 0; i < queue.Count; i++) order.Add(i);
            at = currentIndex;
            if (!Library.Settings.shuffle) return;

            order.RemoveAt(currentIndex);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int tmp = order[i]; order[i] = order[j]; order[j] = tmp;
            }
            order.Insert(0, currentIndex);
            at = 0;
        }

        void Begin(float position, bool autoplay)
        {
            source.Stop();
            source.clip = null;
            started = false;
            Playing = autoplay;
            startAt = Position = position;
            listenedThisPlay = 0;
            countedPlay = false;
            RefreshWindow();
        }

        // Current song, then the next 5, then the previous one (for the back button).
        void RefreshWindow()
        {
            var window = new List<string>();
            if (Current != null)
            {
                for (int step = 0; step <= PreloadAhead; step++)
                    Add(window, queue[order[(at + step) % order.Count]]);
                Add(window, queue[order[(at - 1 + order.Count) % order.Count]]);
            }
            cache.SetWindow(window);
        }

        static void Add(List<string> list, string item) { if (!list.Contains(item)) list.Add(item); }

        public int PreloadedCount()
        {
            var next = new List<string>();
            for (int step = 1; step <= PreloadAhead && step < order.Count; step++)
                Add(next, queue[order[(at + step) % order.Count]]);
            return cache.LoadedCount(next);
        }

        public void Toggle()
        {
            if (Current == null) return;
            Playing = !Playing;
            if (!started) return;
            if (Playing) source.UnPause(); else source.Pause();
        }

        public void Next() { Step(1); }

        public void Previous()
        {
            if (started && Position > 3f) Seek(0f);
            else Step(-1);
        }

        void Step(int direction)
        {
            if (order.Count == 0) return;
            at = (at + direction + order.Count) % order.Count; // the playlist loops
            Begin(0f, true);
        }

        public void Seek(float seconds)
        {
            if (!started) return;
            Position = Mathf.Clamp(seconds, 0f, Mathf.Max(0f, Length - 0.1f));
            source.time = Position;
        }

        void Stop()
        {
            source.Stop();
            source.clip = null;
            queue.Clear();
            order.Clear();
            at = -1;
            started = Playing = false;
            Position = 0f;
            cache.SetWindow(new List<string>());
        }

        void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            double delta = now - lastTick;
            lastTick = now;

            if (deviceChanged)
            {
                deviceChanged = false;
                if (Current != null)
                {
                    float position = Position;
                    source.Stop();
                    cache.Clear();
                    double listened = listenedThisPlay;
                    bool counted = countedPlay;
                    Begin(position, Playing);
                    listenedThisPlay = listened;
                    countedPlay = counted;
                }
                return;
            }

            var path = Current;
            if (path == null) return;

            if (!started)
            {
                if (cache.Failed(path))
                {
                    // Skip unreadable files, but stop if every song in the queue fails.
                    if (++failuresInRow >= order.Count) Stop();
                    else { bool play = Playing; Step(1); Playing = play; }
                    return;
                }
                var clip = cache.Get(path);
                if (clip == null) return;

                failuresInRow = 0;
                source.clip = clip;
                source.Play();
                started = true;
                Seek(startAt);
                if (!Playing) source.Pause();
                return;
            }

            if (Playing)
            {
                if (!source.isPlaying) { Step(1); return; } // song finished
                Position = source.time;
                Track(path, System.Math.Min(delta, 1.0)); // cap so sleep/hitches aren't counted
            }

            saveTimer += Time.unscaledDeltaTime;
            if (saveTimer >= 15f) { saveTimer = 0f; Save(); }
        }

        void Track(string path, double seconds)
        {
            var stat = Library.StatFor(path);
            stat.seconds += seconds;
            Library.Stats.totalSeconds += seconds;

            // A "play" counts after 30 seconds, or half of a shorter song.
            listenedThisPlay += seconds;
            if (!countedPlay && listenedThisPlay >= Mathf.Min(30f, Length * 0.5f))
            {
                countedPlay = true;
                stat.plays++;
            }
        }

        public void Save()
        {
            if (Current != null)
            {
                Library.Settings.lastSong = Current;
                Library.Settings.lastPosition = Position;
            }
            Library.Save();
        }

        void OnApplicationPause(bool paused) { if (paused && Library != null) Save(); }
        void OnApplicationQuit() { if (Library != null) Save(); }
    }
}