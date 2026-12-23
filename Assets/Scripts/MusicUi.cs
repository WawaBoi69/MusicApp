using MusicApp;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Put this on your Canvas and drag your UI objects into the slots.
// Every slot is optional, so you can add things one at a time.
public class MusicUI : MonoBehaviour
{
    [Header("Now playing")]
    public TMP_Text songTitle;
    public TMP_Text timeText;
    public Slider seekSlider;

    [Header("Controls")]
    public Button playButton;
    public Button nextButton;
    public Button previousButton;
    public Sprite playSprite;
    public Sprite pauseSprite;
    public Sprite nextSprite;
    public Sprite previousSprite;
    [Range(0.2f, 1f)] public float iconSize = 0.6f; // how much of the button the icon fills
    Image playIcon;
    public Slider volumeSlider;
    public Toggle shuffleToggle;

    [Header("Lists")]
    public Button rowPrefab;
    public Transform playlistContent;
    public Transform songContent;
    public float rowHeight = 40f;

    [Header("Editing")]
    public TMP_InputField playlistNameInput;
    public Button newPlaylistButton;
    public Button deletePlaylistButton;
    public Button addFolderButton;
    public Button addSongButton;
    public Button removeSongButton;

    [Header("Stats")]
    public TMP_Text statsText;

    MusicController music;
    float statsTimer;

    void Start()
    {
        music = MusicController.Instance;
        if (music == null)
        {
            Debug.LogError("Add MusicController to a GameObject in this scene.");
            enabled = false;
            return;
        }

        if (playButton) playButton.onClick.AddListener(music.TogglePlay);
        if (nextButton) nextButton.onClick.AddListener(music.Next);
        if (previousButton) previousButton.onClick.AddListener(music.Previous);

        if (playButton && playSprite && pauseSprite) playIcon = AddIcon(playButton, playSprite);
        if (nextButton && nextSprite) AddIcon(nextButton, nextSprite);
        if (previousButton && previousSprite) AddIcon(previousButton, previousSprite);

        if (seekSlider)
        {
            seekSlider.minValue = 0f;
            seekSlider.onValueChanged.AddListener(music.Seek);
        }
        if (volumeSlider)
        {
            volumeSlider.minValue = 0f;
            volumeSlider.maxValue = 1f;
            volumeSlider.SetValueWithoutNotify(music.Volume);
            volumeSlider.onValueChanged.AddListener(music.SetVolume);
        }
        if (shuffleToggle)
        {
            shuffleToggle.SetIsOnWithoutNotify(music.Shuffle);
            shuffleToggle.onValueChanged.AddListener(music.SetShuffle);
        }

        if (newPlaylistButton) newPlaylistButton.onClick.AddListener(() =>
        {
            if (!playlistNameInput) return;
            music.CreatePlaylist(playlistNameInput.text);
            playlistNameInput.text = "";
        });
        if (deletePlaylistButton) deletePlaylistButton.onClick.AddListener(() => music.DeletePlaylist(music.ViewedPlaylist));
        if (addFolderButton) addFolderButton.onClick.AddListener(PickFolder);
        else Debug.LogWarning("MusicUI: the Add Folder Button slot is empty.");
        if (addSongButton) addSongButton.onClick.AddListener(PickSongs);
        else Debug.LogWarning("MusicUI: the Add Song Button slot is empty.");
        if (removeSongButton) removeSongButton.onClick.AddListener(() =>
        {
            for (int i = 0; i < music.Songs.Count; i++)
                if (music.Songs[i] == music.CurrentPath) { music.RemoveSong(i); break; }
        });

        SetUpList(playlistContent);
        SetUpList(songContent);
        if (playlistContent && playlistContent == songContent)
            Debug.LogWarning("MusicUI: Playlist Content and Song Content must be two different objects.");

        music.PlaylistsChanged += RefreshPlaylists;
        music.SongsChanged += RefreshSongs;
        RefreshPlaylists();
        RefreshSongs();
    }

    void PickSongs()
    {
        var paths = FilePicker.PickSongs();
        if (paths.Count > 0) Add(() => music.AddSongs(paths));
    }

    void PickFolder()
    {
        var folder = FilePicker.PickFolder();
        if (folder != null) Add(() => music.AddFolder(folder));
    }

    void Add(System.Action add)
    {
        int before = music.Songs.Count;
        add();
        Debug.Log("Added " + (music.Songs.Count - before) + " song(s) to " + music.ViewedPlaylist);
        if (!songContent || !rowPrefab)
            Debug.LogWarning("The list needs both Song Content and Row Prefab to show songs.");
    }

    void OnDestroy()
    {
        if (music == null) return;
        music.PlaylistsChanged -= RefreshPlaylists;
        music.SongsChanged -= RefreshSongs;
    }

    // Draws the icon on top of the button, so the button's own background stays.
    Image AddIcon(Button button, Sprite sprite)
    {
        var label = button.GetComponentInChildren<TMP_Text>();
        if (label) label.gameObject.SetActive(false);

        var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        var rect = (RectTransform)icon.transform;
        rect.SetParent(button.transform, false);
        float edge = (1f - iconSize) * 0.5f;
        rect.anchorMin = new Vector2(edge, edge);
        rect.anchorMax = new Vector2(1f - edge, 1f - edge);
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        icon.sprite = sprite;
        icon.preserveAspect = true; // no stretching
        icon.raycastTarget = false; // clicks go to the button
        return icon;
    }

    void RefreshPlaylists()
    {
        if (!Clear(playlistContent)) return;
        foreach (var name in music.Playlists)
        {
            var playlist = name; // each button needs its own copy
            AddRow(playlistContent, playlist).onClick.AddListener(() => music.OpenPlaylist(playlist));
        }
    }

    void RefreshSongs()
    {
        bool canShow = Clear(songContent);
        Button first = null;
        for (int i = 0; canShow && i < music.Songs.Count; i++)
        {
            int index = i; // each button needs its own copy
            var info = music.Info(music.Songs[i]);
            var row = AddRow(songContent, info.Title + " - " + info.Artist);
            row.onClick.AddListener(() => music.PlaySong(index));
            if (!first) first = row;
        }
        Report(first);
    }

    // Temporary: prints where the song rows ended up.
    void Report(Button first)
    {
        var message = "SONG LIST: playlist '" + music.ViewedPlaylist + "' has " + music.Songs.Count + " song(s).";
        if (!songContent) message += " Song Content slot is EMPTY.";
        else if (!rowPrefab) message += " Row Prefab slot is EMPTY.";
        else
        {
            Canvas.ForceUpdateCanvases();
            var where = songContent.name;
            for (var t = songContent.parent; t != null; t = t.parent) where = t.name + "/" + where;
            message += " Content: " + where + ", size " + ((RectTransform)songContent).rect.size;
            var view = songContent.parent as RectTransform;
            if (view) message += ", parent size " + view.rect.size;
            if (first) message += ", first row size " + ((RectTransform)first.transform).rect.size;
        }
        Debug.Log(message);
    }

    // Makes rows stack from the top and lets the Scroll View scroll through them.
    void SetUpList(Transform content)
    {
        if (!content) return;

        var rect = (RectTransform)content;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, rect.sizeDelta.y);

        var layout = content.GetComponent<VerticalLayoutGroup>();
        if (!layout) layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.spacing = 4f;

        var fitter = content.GetComponent<ContentSizeFitter>();
        if (!fitter) fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    bool Clear(Transform content)
    {
        if (!content || !rowPrefab) return false;
        foreach (Transform child in content) Destroy(child.gameObject);
        return true;
    }

    Button AddRow(Transform content, string label)
    {
        var row = Instantiate(rowPrefab, content);
        row.gameObject.SetActive(true); // in case the row template is switched off
        var size = row.GetComponent<LayoutElement>();
        if (!size) size = row.gameObject.AddComponent<LayoutElement>();
        size.minHeight = size.preferredHeight = rowHeight;

        var text = row.GetComponentInChildren<TMP_Text>();
        text.text = label;
        text.textWrappingMode = TextWrappingModes.NoWrap; // one line per song
        text.overflowMode = TextOverflowModes.Ellipsis;   // cut long names with ...
        return row;
    }

    void Update()
    {
        var path = music.CurrentPath;
        if (playIcon) playIcon.sprite = music.IsPlaying ? pauseSprite : playSprite;
        else if (playButton)
        {
            var label = playButton.GetComponentInChildren<TMP_Text>();
            if (label) label.text = music.IsPlaying ? "Pause" : "Play";
        }
        if (songTitle)
        {
            if (path == null) songTitle.text = "Nothing playing";
            else songTitle.text = (music.IsLoading ? "Loading... " : "") + music.Info(path).Title + " - " + music.Info(path).Artist;
        }
        if (timeText) timeText.text = Time(music.Position) + " / " + Time(music.Length);

        if (seekSlider)
        {
            float max = Mathf.Max(1f, music.Length);
            if (seekSlider.maxValue != max)
            {
                seekSlider.SetValueWithoutNotify(0f); // stops a shorter song from triggering a seek
                seekSlider.maxValue = max;
            }
            seekSlider.SetValueWithoutNotify(music.Position);
        }

        statsTimer -= UnityEngine.Time.unscaledDeltaTime;
        if (statsText && statsTimer <= 0f)
        {
            statsTimer = 1f;
            var top = music.TopSong();
            string artist;
            double seconds;
            bool hasArtist = music.TopArtist(out artist, out seconds);
            statsText.text = "Hours listened: " + music.TotalHours.ToString("0.00")
                + "\nTop song: " + (top == null ? "-" : top.title)
                + "\nTop artist: " + (hasArtist ? artist : "-");
        }
    }

    static string Time(float seconds)
    {
        int s = (int)seconds;
        return (s / 60) + ":" + (s % 60).ToString("00");
    }
}