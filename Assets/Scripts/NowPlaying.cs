using System;
using System.IO;
using System.Text;
using MusicApp;
using UnityEngine;

// Add to the same GameObject as MusicController.
// Keeps a text file up to date with four lines: artist, title, current time, total time.
public class NowPlayingFile : MonoBehaviour
{
    [Tooltip("Full path of the file. Leave empty to use nowplaying.txt in the app's data folder.")]
    public string filePath = "";

    string lastText;
    float timer;

    void Start()
    {
        if (string.IsNullOrEmpty(filePath))
            filePath = Path.Combine(Application.persistentDataPath, "nowplaying.txt");
        Debug.Log("Now playing file: " + filePath);
    }

    void Update()
    {
        timer -= Time.unscaledDeltaTime;
        if (timer > 0f) return;
        timer = 0.25f;

        var music = MusicController.Instance;
        if (music == null) return;

        var path = music.CurrentPath;
        if (path == null) { Write(""); return; }

        var info = music.Info(path);
        // While a song is still loading its length is unknown, so keep the last text.
        if (music.IsLoading) return;
        Write(info.Artist + "\n" + info.Title + "\n" + Clock(music.Position) + "\n" + Clock(music.Length));
    }

    // Empty the file when the app closes so it does not show an old song.
    void OnApplicationQuit() { Write(""); }

    void Write(string text)
    {
        if (text == lastText || string.IsNullOrEmpty(filePath)) return;
        try
        {
            // Lets other programs read the file while we write it.
            using (var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
            }
            lastText = text;
        }
        catch (Exception e) { Debug.LogWarning("Could not write " + filePath + ": " + e.Message); }
    }

    static string Clock(float seconds)
    {
        int s = (int)seconds;
        return (s / 60) + ":" + (s % 60).ToString("00");
    }
}