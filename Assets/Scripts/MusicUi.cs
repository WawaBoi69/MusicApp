using System.Linq;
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
    public TMP_InputField searchInput;
    readonly System.Collections.Generic.List<GameObject> songRows = new System.Collections.Generic.List<GameObject>();
    readonly System.Collections.Generic.List<string> songNames = new System.Collections.Generic.List<string>();

    [Header("Editing")]
    public TMP_InputField playlistNameInput;
    public Button newPlaylistButton;
    public Button deletePlaylistButton;
    public Button addFolderButton;
    public Button addSongButton;
    public Button removeSongButton;

    [Header("Fix title / artist")]
    public Button editButton;
    public GameObject editPanel;
    public TMP_InputField titleInput;
    public TMP_InputField artistInput;
    public Button saveEditButton;
    string editingPath;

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

        if (editPanel) editPanel.SetActive(false);
        if (editButton) editButton.onClick.AddListener(OpenEditor);
        if (saveEditButton) saveEditButton.onClick.AddListener(SaveEdit);

        if (searchInput) searchInput.onValueChanged.AddListener(Search);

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

    // Remembers which song you are editing, even if the next one starts while you type.
    void OpenEditor()
    {
        // Pressing the edit button again closes the panel without saving.
        if (editPanel && editPanel.activeSelf) { editPanel.SetActive(false); editingPath = null; return; }

        var path = music.CurrentPath;
        if (path == null || !titleInput || !artistInput) return;
        editingPath = path;
        titleInput.text = music.Info(path).Title;
        artistInput.text = music.Info(path).Artist;
        if (editPanel) editPanel.SetActive(true);
    }

    void SaveEdit()
    {
        if (editingPath == null) return;
        var list = songContent as RectTransform;
        var scroll = list ? list.anchoredPosition : Vector2.zero;

        music.EditSong(editingPath, titleInput.text, artistInput.text);

        if (list) list.anchoredPosition = scroll; // stay at the same place in the list
        editingPath = null;
        statsTimer = 0f;
        if (editPanel) editPanel.SetActive(false);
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
        songRows.Clear();
        songNames.Clear();
        if (!Clear(songContent)) return;
        for (int i = 0; i < music.Songs.Count; i++)
        {
            int index = i; // each button needs its own copy
            var info = music.Info(music.Songs[i]);
            var name = info.Title + " - " + info.Artist;
            var row = AddRow(songContent, name);
            row.onClick.AddListener(() => music.PlaySong(index));
            songRows.Add(row.gameObject);
            songNames.Add(name);
        }
        if (searchInput) Search(searchInput.text);
    }

    // Shows only songs containing every typed word, in any order, ignoring capitals.
    void Search(string query)
    {
        var words = query.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < songRows.Count; i++)
        {
            bool match = true;
            foreach (var word in words)
                if (songNames[i].IndexOf(word, System.StringComparison.OrdinalIgnoreCase) < 0) { match = false; break; }
            songRows[i].SetActive(match);
        }
        // Jump back to the top so the first results are visible.
        if (songContent) ((RectTransform)songContent).anchoredPosition = Vector2.zero;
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
            ShowStats();
        }
    }

    // Ranked by number of plays. Time listened only breaks ties.
    void ShowStats()
    {
        var played = music.RankedSongs(int.MaxValue).Where(x => x.plays > 0).ToList();

        var topSong = played.OrderByDescending(x => x.plays).ThenByDescending(x => x.seconds).FirstOrDefault();

        // An artist's count is the plays of all their songs added together.
        var topArtist = played
            .Where(x => !string.IsNullOrEmpty(x.artist) && x.artist != TagReader.UnknownArtist)
            .GroupBy(x => ArtistKey(x.artist))
            .OrderByDescending(g => g.Sum(x => x.plays))
            .ThenByDescending(g => g.Sum(x => x.seconds))
            .FirstOrDefault();

        var t = System.TimeSpan.FromHours(music.TotalHours);
        statsText.text = "Listening time: " + string.Format("{0:00}:{1:00}:{2:00}:{3:00}", t.Days, t.Hours, t.Minutes, t.Seconds)
            + "\nTop song: " + (topSong == null ? "-" : topSong.title + " (" + Plays(topSong.plays) + ")")
            + "\nTop artist: " + (topArtist == null ? "-" : topArtist.GroupBy(x => x.artist).OrderByDescending(g => g.Sum(x => x.plays)).First().Key + " (" + Plays(topArtist.Sum(x => x.plays)) + ")");
    }

    // "A.B. Cee", "ab cee" and "ABCEE" all become "abcee".
    static string ArtistKey(string artist)
    {
        var key = new string(artist.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return key.Length > 0 ? key : artist; // a name made only of symbols stays as it is
    }

    static string Plays(int count) { return count + (count == 1 ? " play" : " plays"); }

    static string Time(float seconds)
    {
        int s = (int)seconds;
        return (s / 60) + ":" + (s % 60).ToString("00");
    }
}