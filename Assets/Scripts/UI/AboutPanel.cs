using XCon.Endgame;
using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "About & How to Play" window opened from the game menu. Tabs with scrollable text.
/// The texts live in <see cref="AboutContent"/> so they are easy to edit.
/// </summary>
public sealed class AboutPanel : MonoBehaviour
{
    private static readonly Color TabIdle = new(1f, 1f, 1f, 0.55f);
    private static readonly Color TabActive = new(1f, 0.86f, 0.45f, 1f);

    private GameObject root;
    private Text bodyText;
    private ScrollRect scroll;
    private Image[] tabImages;
    private GameObject highscoreView;
    private Text[] highscoreColumns;
    private int highscoreListIndex;
    private Image[] highscoreModeImages;

    // One button per highscore list: Mission at each length, then Endurance.
    private static readonly (GameMode mode, MissionLengthOption length, string label)[] HighscoreLists =
    {
        (GameMode.Mission, MissionLengthOption.Standard, "Mission"),
        (GameMode.Mission, MissionLengthOption.Min30, "Mission 30"),
        (GameMode.Mission, MissionLengthOption.Min45, "Mission 45"),
        (GameMode.Mission, MissionLengthOption.Min60, "Mission 60"),
        (GameMode.Endurance, MissionLengthOption.Standard, "Endurance"),
    };

    public bool IsOpen => root != null && root.activeSelf;

    public static AboutPanel Create(Transform canvas)
    {
        var host = new GameObject("AboutPanelHost", typeof(RectTransform));
        host.transform.SetParent(canvas, false);
        var panel = host.AddComponent<AboutPanel>();
        panel.Build(canvas);
        return panel;
    }

    public void Open(int tab = 0)
    {
        root.SetActive(true);
        root.transform.SetAsLastSibling();
        ShowTab(tab);
    }

    public void OpenHighscores() => Open(AboutContent.HighscoresTab);

    public void Close()
    {
        if (root != null)
        {
            root.SetActive(false);
        }
    }

    private void Build(Transform canvas)
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

        // Full-screen dim backdrop: blocks clicks to the game; clicking it closes the window.
        root = new GameObject("AboutBackdrop", typeof(Image), typeof(Button));
        root.transform.SetParent(canvas, false);
        Stretch(root.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
        var backdropButton = root.GetComponent<Button>();
        backdropButton.transition = Selectable.Transition.None;
        backdropButton.onClick.AddListener(Close);

        var panel = new GameObject("AboutWindow", typeof(Image));
        panel.transform.SetParent(root.transform, false);
        var panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(1100f, 800f);
        panel.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.11f, 0.97f);

        // Tabs.
        var tabs = AboutContent.Tabs;
        tabImages = new Image[tabs.Length];
        const float tabWidth = 168f;
        const float tabGap = 10f;
        var startX = -((tabs.Length * tabWidth) + ((tabs.Length - 1) * tabGap)) / 2f + tabWidth / 2f;
        for (var i = 0; i < tabs.Length; i++)
        {
            var index = i;
            var tab = CreateButton(panel.transform, font, tabs[i].Title, new Vector2(0.5f, 1f), new Vector2(startX + i * (tabWidth + tabGap), -38f), new Vector2(tabWidth, 44f));
            tab.onClick.AddListener(() => ShowTab(index));
            tabImages[i] = tab.GetComponent<Image>();
        }

        // Scrollable body.
        var viewport = new GameObject("Viewport", typeof(Image), typeof(RectMask2D));
        viewport.transform.SetParent(panel.transform, false);
        var viewportRect = viewport.GetComponent<RectTransform>();
        Stretch(viewportRect, new Vector2(28f, 84f), new Vector2(-48f, -76f));
        viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.03f);

        var content = new GameObject("Content", typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        var contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.offsetMin = Vector2.zero;
        contentRect.offsetMax = Vector2.zero;
        var layout = content.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(22, 22, 18, 28);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var textGo = new GameObject("Text", typeof(Text));
        textGo.transform.SetParent(content.transform, false);
        bodyText = textGo.GetComponent<Text>();
        bodyText.font = font;
        bodyText.fontSize = 19;
        bodyText.lineSpacing = 1.1f;
        bodyText.supportRichText = true;
        bodyText.alignment = TextAnchor.UpperLeft;
        bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        bodyText.verticalOverflow = VerticalWrapMode.Overflow;
        bodyText.color = new Color(0.92f, 0.93f, 0.95f, 1f);
        bodyText.raycastTarget = false;

        scroll = viewport.AddComponent<ScrollRect>();
        scroll.viewport = viewportRect;
        scroll.content = contentRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        scroll.verticalScrollbar = CreateScrollbar(panel.transform);
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        BuildHighscoreView(panel.transform, font);

        var close = CreateButton(panel.transform, font, "Close", new Vector2(0.5f, 0f), new Vector2(0f, 42f), new Vector2(200f, 46f));
        close.onClick.AddListener(Close);

        var hint = new GameObject("Hint", typeof(Text));
        hint.transform.SetParent(panel.transform, false);
        var hintRect = hint.GetComponent<RectTransform>();
        hintRect.anchorMin = hintRect.anchorMax = new Vector2(1f, 0f);
        hintRect.pivot = new Vector2(1f, 0.5f);
        hintRect.anchoredPosition = new Vector2(-30f, 42f);
        hintRect.sizeDelta = new Vector2(320f, 30f);
        var hintText = hint.GetComponent<Text>();
        hintText.font = font;
        hintText.fontSize = 15;
        hintText.alignment = TextAnchor.MiddleRight;
        hintText.color = new Color(1f, 1f, 1f, 0.45f);
        hintText.text = "Mouse wheel to scroll  ·  Esc to close";
        hintText.raycastTarget = false;

        root.SetActive(false);
    }

    private void ShowTab(int index)
    {
        var tabs = AboutContent.Tabs;
        index = Mathf.Clamp(index, 0, tabs.Length - 1);

        var isHighscores = index == AboutContent.HighscoresTab;
        scroll.gameObject.SetActive(!isHighscores);
        scroll.verticalScrollbar.gameObject.SetActive(!isHighscores);
        highscoreView.SetActive(isHighscores);
        if (isHighscores)
        {
            // Open on the list for the mode being played (Training has none).
            // Open on the list for the game being played (or set up).
            highscoreListIndex = GameModes.Active == GameMode.Endurance
                ? HighscoreLists.Length - 1
                : Mathf.Max(0, Array.FindIndex(HighscoreLists, l => l.mode == GameMode.Mission && l.length == MissionLength.Active));
            FillHighscores();
        }
        else
        {
            bodyText.text = tabs[index].Body();
        }

        for (var i = 0; i < tabImages.Length; i++)
        {
            tabImages[i].color = i == index ? TabActive : TabIdle;
        }

        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = 1f;
    }

    private void BuildHighscoreView(Transform panel, Font font)
    {
        highscoreView = new GameObject("Highscores", typeof(RectTransform));
        highscoreView.transform.SetParent(panel, false);
        Stretch(highscoreView.GetComponent<RectTransform>(), new Vector2(28f, 84f), new Vector2(-28f, -76f));

        // Mission (per length) / Endurance switch.
        highscoreModeImages = new Image[HighscoreLists.Length];
        for (var i = 0; i < HighscoreLists.Length; i++)
        {
            var index = i;
            var button = CreateButton(highscoreView.transform, font, HighscoreLists[i].label, new Vector2(0.5f, 1f), new Vector2((i - (HighscoreLists.Length - 1) / 2f) * 184f, -18f), new Vector2(174f, 36f));
            button.onClick.AddListener(() =>
            {
                highscoreListIndex = index;
                FillHighscores();
            });
            highscoreModeImages[i] = button.GetComponent<Image>();
        }

        var levels = (DifficultyLevel[])Enum.GetValues(typeof(DifficultyLevel));
        highscoreColumns = new Text[levels.Length];
        for (var i = 0; i < levels.Length; i++)
        {
            var column = new GameObject($"Column{levels[i]}", typeof(Image));
            column.transform.SetParent(highscoreView.transform, false);
            var rect = column.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2((float)i / levels.Length, 0f);
            rect.anchorMax = new Vector2((float)(i + 1) / levels.Length, 1f);
            rect.offsetMin = new Vector2(i == 0 ? 0f : 8f, 0f);
            rect.offsetMax = new Vector2(i == levels.Length - 1 ? 0f : -8f, -48f);
            column.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.03f);

            var textGo = new GameObject("Text", typeof(Text));
            textGo.transform.SetParent(column.transform, false);
            Stretch(textGo.GetComponent<RectTransform>(), new Vector2(18f, 14f), new Vector2(-14f, -16f));
            var text = textGo.GetComponent<Text>();
            text.font = font;
            text.fontSize = 18;
            text.lineSpacing = 1.05f;
            text.supportRichText = true;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.color = new Color(0.92f, 0.93f, 0.95f, 1f);
            text.raycastTarget = false;
            highscoreColumns[i] = text;
        }

        highscoreView.SetActive(false);
    }

    private void FillHighscores()
    {
        var levels = (DifficultyLevel[])Enum.GetValues(typeof(DifficultyLevel));
        for (var i = 0; i < levels.Length && i < highscoreColumns.Length; i++)
        {
            var list = HighscoreLists[highscoreListIndex];
            highscoreColumns[i].text = BuildHighscoreColumn(list.mode, levels[i], list.length);
        }

        for (var i = 0; i < highscoreModeImages.Length; i++)
        {
            highscoreModeImages[i].color = i == highscoreListIndex ? TabActive : TabIdle;
        }
    }

    private static string BuildHighscoreColumn(GameMode mode, DifficultyLevel level, MissionLengthOption length)
    {
        var sb = new StringBuilder();
        var isSelected = level == Difficulty.Selected && mode == GameModes.Selected
                         && (mode != GameMode.Mission || length == MissionLength.Selected);
        var current = isSelected ? "  <size=15><color=#9FD3FF>(selected)</color></size>" : string.Empty;
        var minutes = mode == GameMode.Mission ? $"  <size=16><color=#9AA3AD>{MissionLength.MinutesFor(length, level)} min</color></size>" : string.Empty;
        sb.Append($"<size=24><b><color=#FFDB73>{Difficulty.For(level).Label}</color></b></size>{minutes}{current}\n\n");

        var entries = HighscoreTable.Load(mode, level, length);
        if (entries.Count == 0)
        {
            sb.Append("<i><color=#9AA3AD>No results yet.\nFinish a mission on this\ndifficulty to get on the list.</color></i>");
            return sb.ToString();
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var name = string.IsNullOrWhiteSpace(e.name) ? "Commander" : e.name.Replace('<', '(').Replace('>', ')');
            var medal = string.IsNullOrEmpty(e.medal) ? string.Empty : $"  ·  <color={MedalColor(e.medal)}>{e.medal}</color>";
            // Ending label for newer entries; older ones only say whether the mission failed.
            var outcomeLabel = MissionOutcome.ColoredLabelFromKey(e.outcome);
            var failed = !string.IsNullOrEmpty(outcomeLabel)
                ? $"  ·  {outcomeLabel}"
                : e.victory ? string.Empty : "  ·  <color=#FF9B9B>failed</color>";
            var score = e.score.ToString("N0", CultureInfo.InvariantCulture);
            var rankPrefix = string.IsNullOrEmpty(e.rank) || !Enum.TryParse(e.rank, out CommanderRank held)
                ? string.Empty
                : $"<color=#FFDB73>{CommanderCareer.ShortLabel(held)}</color> ";
            sb.Append($"<b>{i + 1}.</b>  {rankPrefix}{name}\n");
            if (mode == GameMode.Endurance)
            {
                // Endurance always ends in failure; time held is the headline.
                sb.Append($"      <b>{e.seconds / 60}:{e.seconds % 60:00}</b>  ·  {score} pts{medal}{(string.IsNullOrEmpty(outcomeLabel) ? string.Empty : "  ·  " + outcomeLabel)}  ·  <color=#9AA3AD>{FormatDate(e.dateUtc)}</color>\n");
            }
            else
            {
                sb.Append($"      <b>{score}</b>{medal}{failed}  ·  <color=#9AA3AD>{FormatDate(e.dateUtc)}</color>\n");
            }
        }

        return sb.ToString();
    }

    private static string MedalColor(string medal) => medal switch
    {
        "Gold" => "#FFD34D",
        "Silver" => "#D7DEE6",
        "Bronze" => "#E0A060",
        _ => "#FFFFFF",
    };

    private static string FormatDate(string isoUtc)
    {
        return DateTime.TryParse(isoUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
            ? date.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture)
            : string.Empty;
    }

    private static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static Button CreateButton(Transform parent, Font font, string label, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var go = new GameObject(label + "Button", typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        go.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.92f);

        var textGo = new GameObject("Label", typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        Stretch(textGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
        var text = textGo.GetComponent<Text>();
        text.font = font;
        text.fontSize = 19;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.12f, 0.12f, 0.12f, 1f);
        text.text = label;
        return go.GetComponent<Button>();
    }

    private static Scrollbar CreateScrollbar(Transform panel)
    {
        var bar = new GameObject("Scrollbar", typeof(Image), typeof(Scrollbar));
        bar.transform.SetParent(panel, false);
        var barRect = bar.GetComponent<RectTransform>();
        barRect.anchorMin = new Vector2(1f, 0f);
        barRect.anchorMax = new Vector2(1f, 1f);
        barRect.pivot = new Vector2(1f, 0.5f);
        barRect.offsetMin = new Vector2(-40f, 84f);
        barRect.offsetMax = new Vector2(-28f, -76f);
        bar.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.08f);

        var area = new GameObject("SlidingArea", typeof(RectTransform));
        area.transform.SetParent(bar.transform, false);
        Stretch(area.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);

        var handle = new GameObject("Handle", typeof(Image));
        handle.transform.SetParent(area.transform, false);
        Stretch(handle.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
        handle.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.45f);

        var scrollbar = bar.GetComponent<Scrollbar>();
        scrollbar.handleRect = handle.GetComponent<RectTransform>();
        scrollbar.targetGraphic = handle.GetComponent<Image>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        return scrollbar;
    }
}

/// <summary>The texts shown in the About window. Unity rich text: &lt;b&gt;, &lt;i&gt;, &lt;size&gt;, &lt;color&gt;.</summary>
public static class AboutContent
{
    public readonly struct Tab
    {
        public Tab(string title, Func<string> body)
        {
            Title = title;
            Body = body;
        }

        public string Title { get; }
        public Func<string> Body { get; }
    }

    private const string Head = "<size=26><b><color=#FFDB73>";
    private const string HeadEnd = "</color></b></size>";
    private const string Sub = "<size=21><b><color=#9FD3FF>";
    private const string SubEnd = "</color></b></size>";

    public static readonly Tab[] Tabs =
    {
        new("About", About),
        new("How to Play", HowToPlay),
        new("Game Concepts", Concepts),
        new("Coming Later", ComingLater),
        new("Highscores", () => string.Empty), // Drawn by AboutPanel as three columns.
        new("Service Record", ServiceRecord),
    };

    public const int HowToPlayTab = 1;
    public const int HighscoresTab = 4;
    public const int ServiceRecordTab = 5;

    private static string ServiceRecord()
    {
        var name = CommanderCareer.ViewedCommander;
        var merit = CommanderCareer.LoadMerit(name);
        var rank = CommanderCareer.RankFor(merit);
        var record = CommanderCareer.LoadRecord(name);
        var sb = new StringBuilder();

        sb.Append($"<size=34><b><color=#FFDB73>{CommanderCareer.Label(rank)}</color> {Safe(name)}</b></size>\n");
        sb.Append($"{RankBar(merit, rank)}  {CommanderCareer.ProgressText(merit)}\n");
        if (!CommanderCareer.IsTopRank(rank))
        {
            var next = CommanderCareer.Next(rank);
            sb.Append($"<color=#9AA3AD>Next: {CommanderCareer.Label(next)}  —  {CommanderCareer.UnlockText(next)}</color>\n");
        }

        sb.Append($"\n{Sub}Bonuses in effect{SubEnd}\n");
        if (rank == CommanderRank.Recruit)
        {
            sb.Append("<color=#9AA3AD>None yet. Earn merit in Mission or Endurance games.</color>\n");
        }

        for (var r = CommanderRank.Corporal; r <= rank; r++)
        {
            sb.Append($"  •  <b>{CommanderCareer.Label(r)}</b>: {CommanderCareer.UnlockText(r)}\n");
        }

        sb.Append($"\n{Sub}Commendations  {record.commendations.Count} / {CommanderCareer.Commendations.Length}{SubEnd}\n");
        foreach (var c in CommanderCareer.Commendations)
        {
            var earned = record.commendations.Find(e => e.id == c.Id);
            sb.Append(string.IsNullOrEmpty(earned.id)
                ? $"  <color=#6B7480>•  {c.Title}  —  {c.Description}  (+{c.Merit})</color>\n"
                : $"  <color=#FFDB73>•  <b>{c.Title}</b></color>  —  {c.Description}  <color=#9AA3AD>{ShortDate(earned.dateUtc)}</color>\n");
        }

        sb.Append($"\n{Sub}Statistics{SubEnd}\n");
        if (record.GamesPlayed == 0)
        {
            sb.Append("<color=#9AA3AD>No games on record. Finished Mission and Endurance games are recorded here; Training is not.</color>\n");
        }
        else
        {
            sb.Append($"Games played: <b>{record.GamesPlayed}</b>   (Mission {record.missionGames}  ·  Endurance {record.enduranceGames})\n");
            if (record.missionGames > 0)
            {
                sb.Append($"Missions won: <b>{record.missionWins} / {record.missionGames}</b>   ·   Best Mission score: <b>{record.bestMissionScore.ToString("N0", CultureInfo.InvariantCulture)}</b>\n");
            }

            if (record.enduranceGames > 0)
            {
                sb.Append($"Longest Endurance hold: <b>{Clock(record.bestEnduranceSeconds)}</b>\n");
            }

            sb.Append($"Medals: <color=#FFD34D>Gold {record.gold}</color>  ·  <color=#D7DEE6>Silver {record.silver}</color>  ·  <color=#E0A060>Bronze {record.bronze}</color>\n");
            sb.Append($"Promotions: <b>{record.promotions}</b>   ·   Time in command: <b>{Duration(record.totalSeconds)}</b>");
            sb.Append(string.IsNullOrEmpty(record.firstGameUtc) ? "\n" : $"   ·   Serving since {ShortDate(record.firstGameUtc)}\n");

            sb.Append($"\n{Sub}Recent operations{SubEnd}\n");
            foreach (var game in record.recent)
            {
                sb.Append(RecentLine(game));
            }
        }

        var roster = CommanderCareer.LoadRoster();
        roster.RemoveAll(n => string.Equals(n.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (roster.Count > 0)
        {
            sb.Append($"\n{Sub}Other commanders on this device{SubEnd}\n");
            foreach (var other in roster)
            {
                var otherMerit = CommanderCareer.LoadMerit(other);
                sb.Append($"  •  <color=#FFDB73>{CommanderCareer.Label(CommanderCareer.RankFor(otherMerit))}</color> {Safe(other)}  <color=#9AA3AD>{otherMerit.ToString("N0", CultureInfo.InvariantCulture)} merit</color>\n");
            }

            sb.Append("<color=#9AA3AD>Type a name on the welcome screen to play as that commander.</color>\n");
        }

        return sb.ToString();
    }

    private static string RecentLine(CommanderCareer.GameRecord game)
    {
        var mode = Enum.TryParse(game.mode, out GameMode m) ? GameModes.Label(m) : game.mode;
        if (game.minutes > 0)
        {
            mode += $" {game.minutes} min";
        }
        var level = Enum.TryParse(game.difficulty, out DifficultyLevel d) ? Difficulty.For(d).Label : game.difficulty;
        var isEndurance = game.mode == nameof(GameMode.Endurance);
        var outcomeLabel = MissionOutcome.ColoredLabelFromKey(game.outcome);
        var result = isEndurance
            ? $"held <b>{Clock(game.seconds)}</b>" + (string.IsNullOrEmpty(outcomeLabel) ? string.Empty : $", {outcomeLabel}")
            : !string.IsNullOrEmpty(outcomeLabel)
                ? outcomeLabel
                : game.victory ? "<color=#8CFF8C>won</color>" : "<color=#FF9B9B>failed</color>";
        var meritText = game.merit < 0
            ? $"<color=#FF9B9B>{game.merit} merit</color>"
            : $"<color=#9FD3FF>+{game.merit} merit</color>";
        var medal = string.IsNullOrEmpty(game.medal) ? string.Empty : $"  ·  {MedalTag(game.medal)}";
        var promoted = string.IsNullOrEmpty(game.promotedTo) ? string.Empty : $"  ·  <color=#FFDB73><b>promoted to {game.promotedTo}</b></color>";
        if (game.commendations != null)
        {
            foreach (var id in game.commendations)
            {
                var c = CommanderCareer.FindCommendation(id);
                promoted += c == null ? string.Empty : $"  ·  <color=#FFDB73>{c.Title}</color>";
            }
        }
        return $"  <color=#9AA3AD>{ShortDate(game.dateUtc)}</color>  {mode}, {level}  ·  {result}  ·  {game.score.ToString("N0", CultureInfo.InvariantCulture)} pts{medal}  ·  {meritText}{promoted}\n";
    }

    private static string MedalTag(string medal) => medal switch
    {
        "Gold" => "<color=#FFD34D>Gold</color>",
        "Silver" => "<color=#D7DEE6>Silver</color>",
        "Bronze" => "<color=#E0A060>Bronze</color>",
        _ => medal,
    };

    /// <summary>A text progress bar towards the next rank (full at top rank).</summary>
    private static string RankBar(int merit, CommanderRank rank)
    {
        const int Segments = 30;
        var filled = Segments;
        if (!CommanderCareer.IsTopRank(rank))
        {
            var from = CommanderCareer.MeritNeeded(rank);
            var to = CommanderCareer.MeritNeeded(CommanderCareer.Next(rank));
            filled = Mathf.Clamp(Mathf.FloorToInt(Segments * (merit - from) / (float)Mathf.Max(1, to - from)), 0, Segments);
        }

        return $"<b><color=#FFDB73>{new string('|', filled)}</color><color=#3A4350>{new string('|', Segments - filled)}</color></b>";
    }

    private static string Safe(string name) => string.IsNullOrWhiteSpace(name) ? "Commander" : name.Trim().Replace('<', '(').Replace('>', ')');

    private static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    private static string Duration(int seconds) => seconds >= 3600 ? $"{seconds / 3600} h {seconds % 3600 / 60} min" : $"{seconds / 60} min";

    private static string ShortDate(string isoUtc) =>
        DateTime.TryParse(isoUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
            ? date.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture)
            : "—";

    private static string About() =>
        $"<size=34><b>{Application.productName}</b></size>\n" +
        $"Version {Application.version}\n" +
        $"Created by {Application.companyName}\n\n" +
        $"{Head}The story{HeadEnd}\n" +
        "Nobody volunteers for X-Con.\n\n" +
        "Officially it is a recruitment service. In practice it recruits people with a past: " +
        "ex-convicts, former smugglers and drifters who know how criminal networks really work. " +
        "The sky is no longer empty. Alien crews scout, raid and challenge us, and human smugglers " +
        "fly stolen craft of their own. It takes someone who has been on the wrong side of the law " +
        "to read them.\n\n" +
        "You are their Commander. Watch the map, read the reports, and decide how X-Con answers " +
        "each contact. The public, the permit office and your own crew are all watching.\n\n" +
        $"{Head}This demo{HeadEnd}\n" +
        "Three ways to play, chosen on the welcome screen or in the menu:\n" +
        "<b>Mission</b>  —  hold the line until the clock runs out. 15 minutes on Normal and Hard, " +
        "20 minutes on Easy (longer, but slower and more forgiving).\n" +
        "<b>Endurance</b>  —  no clock. Contacts come faster and faster. How long can you last?\n" +
        "<b>Training</b>  —  no fail and no highscores. Press U to call in a contact whenever you like.\n\n" +
        $"{Head}Credits{HeadEnd}\n" +
        $"Game design and development: {Application.companyName}\n" +
        "Made with Unity.";

    private static string HowToPlay() =>
        $"{Head}Goal{HeadEnd}\n" +
        "<b>Mission:</b> survive until the timer reaches 0:00.  <b>Endurance:</b> survive as long as you can; " +
        "every minute brings more contacts and less time to answer.  <b>Training:</b> practise freely.\n\n" +
        "In Mission and Endurance three things can break a run:\n" +
        "  •  <b>Permit Risk</b> reaches 100,\n" +
        "  •  <b>Cartel Power</b> reaches 100, or\n" +
        "  •  you miss too many contacts in a row (3 on Normal, 5 on Easy, 2 on Hard).\n\n" +
        $"{Head}Reprieves{HeadEnd}\n" +
        "The first time something breaks, you may get a <b>setback</b> instead of losing: Easy gives 2 reprieves, " +
        "Normal 1 and Hard none. The HUD shows how many are left. Each setback costs " +
        $"{XCon.Endgame.SetbackRules.ScorePenalty} points and leaves a lasting mark on the run:\n" +
        "  •  <b>Oversight Hearing</b> (Permit Risk): it drops to 50, but rises 25% faster from then on.\n" +
        "  •  <b>Cartels Take a Region</b> (Cartel Power): it drops to 50, but more Mules fly from then on.\n" +
        "  •  <b>Command Shake-up</b> (miss streak): the streak is cleared, but you get 10% less time to answer.\n" +
        "With no reprieves left, the next break ends the run.\n\n" +
        $"{Head}Endings{HeadEnd}\n" +
        "<b>Win</b>  —  the clock runs out with X-Con standing. How you won is on record: " +
        "<b>Network Broken</b> (broker exposed), <b>Comeback</b> (won after a setback), <b>Shadow Win</b> (cartel power 60+), " +
        "<b>Narrow Win</b> (permit risk near the limit) or <b>Clean Sweep</b> (no setbacks, low permit risk and cartel power).\n" +
        "<b>X-Con Carries On</b>  —  the cartels took the coast or command collapsed. The mission failed, " +
        "but the programme survives: you get merit, without the survival bonus.\n" +
        "<b>X-Con Shut Down</b>  —  permit risk broke, or anything broke after an Oversight Hearing earlier in the run. " +
        $"No merit from the game and -{MissionOutcome.ShutDownMeritPenalty} merit, but never below the start of your rank: " +
        "you can't lose a rank. In Endurance, holding 10 minutes spares you the penalty.\n\n" +
        $"{Head}A contact, step by step{HeadEnd}\n" +
        "1.  A UFO appears on the map.\n" +
        "2.  An <b>Analysis</b> report describes it: who is likely behind it, what they seem to want, crew size.\n" +
        "3.  A few seconds later you are asked to respond. Answer before the countdown ends, or the contact is missed.\n\n" +
        $"{Sub}Your four responses{SubEnd}\n" +
        "<b>1  Ignore</b>  —  do nothing. Fine for false alarms, costly for real threats.\n" +
        "<b>2  Track</b>  —  follow and scan it. Low risk, and it reveals what a cargo craft carries.\n" +
        "<b>3  Intercept</b>  —  shoot it down. Stops it, but a wreck can spill its cargo, and an alien craft may come down intact.\n" +
        "<b>4  Dispatch</b>  —  send the squad. Best when people are at risk or cargo should be recovered intact.\n\n" +
        $"{Head}Strategic priority{HeadEnd}\n" +
        "Choose what X-Con focuses on. You can change it at any time.\n" +
        "<b>Q  Coverage</b>  —  watch more of the sky: more contacts, more chances to score.\n" +
        "<b>W  Research</b>  —  fewer contacts, and Education grows much faster.\n" +
        "<b>E  Response</b>  —  more time to answer, and outcomes raise less Permit Risk.\n\n" +
        $"{Head}All keys{HeadEnd}\n" +
        "<b>1 – 4</b>   Answer a contact (Ignore / Track / Intercept / Dispatch)\n" +
        "<b>Q W E</b>   Strategic priority (Coverage / Research / Response)\n" +
        "<b>H</b>   Send the hazmat team to the oldest hazard site\n" +
        "<b>R</b>   Send the recovery team to the most urgent crash site\n" +
        "<b>L</b>   Change the squad kit (Standard / Hazmat / Heavy / Recon)\n" +
        "<b>Esc</b>   Close the current message; press again for the menu\n" +
        "<b>Menu  Leave Fullscreen</b>   Exit fullscreen in the browser (or hold Esc)\n" +
        "<b>U</b>   Call in a contact (Training only)\n" +
        "<b>Shift+R</b>   Drop a test crash site (Training only)\n" +
        "<b>M</b>   Jump to the next rank, to try its bonus; <b>Shift+M</b> resets your career (Training only)\n\n" +
        $"{Head}Score and medals{HeadEnd}\n" +
        "You score for answered contacts, coverage, Education and every second you survive. " +
        "Missed contacts and Permit Risk cost points. Bronze, Silver and Gold medals unlock at " +
        "higher scores; the HUD shows the next one. Harder difficulties multiply your score. " +
        "The Highscores list keeps your top 10 for each mode and difficulty, and for each mission length. " +
        "Longer missions need higher scores for each medal, and contacts slowly speed up after the standard length.\n\n" +
        CareerSection() +
        $"{Head}Tips{HeadEnd}\n" +
        "  •  Read the Analysis report before you answer: the segment and intent tell you a lot.\n" +
        "  •  Track when you are unsure. Intercept when behaviour turns hostile. Dispatch when civilians are at risk.\n" +
        "  •  Watch the 'Archangel Protocol Brief' posts for clues about intent.\n" +
        "  •  Clean up hazard sites quickly: they raise Permit Risk every minute they stay open.\n" +
        "  •  When a craft comes down, press R at once: the salvagers are already on their way.";

    private static string CareerSection()
    {
        var sb = new StringBuilder();
        sb.Append($"{Head}Rank{HeadEnd}\n");
        sb.Append("Every Mission or Endurance game earns <b>merit</b>: your score ÷ 10, plus ");
        sb.Append($"{CommanderCareer.BronzeBonus} / {CommanderCareer.SilverBonus} / {CommanderCareer.GoldBonus} for a Bronze / Silver / Gold medal ");
        sb.Append($"and {CommanderCareer.SurvivalBonus} for surviving (in Endurance: holding {Mathf.RoundToInt(CommanderCareer.EnduranceSurvivalSeconds / 60f)} minutes). ");
        sb.Append("Training earns none. Each commander name has its own career, and a new rank applies from the next game. ");
        sb.Append("<b>Commendations</b> are one-off awards for feats such as winning without a miss; each pays extra merit the first time. ");
        sb.Append("The <b>Service Record</b> tab shows your rank, commendations, medals and recent games.\n");
        for (var r = CommanderRank.Recruit; r <= CommanderRank.General; r++)
        {
            var unlock = CommanderCareer.UnlockText(r);
            sb.Append($"<b>{CommanderCareer.Label(r)}</b>  {CommanderCareer.MeritNeeded(r):N0}");
            sb.Append(string.IsNullOrEmpty(unlock) ? "\n" : $"  —  {unlock}\n");
        }

        sb.Append("\n");
        return sb.ToString();
    }

    private static string Concepts() =>
        $"{Head}Who is out there{HeadEnd}\n" +
        "Every contact belongs to a <b>segment</b>:\n" +
        "<b>Grey</b>  —  observers. They scout, probe and misdirect. Secure your data and avoid escalation.\n" +
        "<b>Dark</b>  —  dangerous and unpredictable. Some put on 'challenge' displays to provoke you. Keep your teams anchored.\n" +
        "<b>Green</b>  —  enforcers. Raids and coordinated pressure. Certified response teams are needed.\n" +
        "<b>Human</b>  —  people flying craft of their own, mostly criminal smugglers.\n\n" +
        "Each segment <b>escalates</b> through three stages, Probe, Commit and Overreach, " +
        "depending on how you have handled it so far.\n\n" +
        $"{Head}Your meters{HeadEnd}\n" +
        "<b>Education</b>  —  how well trained the public and your teams are. Higher Education makes " +
        "your responses more likely to succeed. It grows from research and education bulletins.\n" +
        "<b>Permit Risk</b>  —  the political and legal heat on X-Con. Bad calls, public operations and " +
        "open hazard sites raise it. At 100 your permit is pulled.\n" +
        "<b>Cartel Power</b>  —  how strong the smuggling cartels are. Every delivered Mule cargo feeds it, " +
        "and so do wrecks lost to salvagers and nuclear blackmail. Recovering, downing or scanning Mules cuts it, " +
        "and so do NIA's breakthroughs: mapping the route, raiding the depot and exposing the broker. " +
        "At 100 the cartels take over a region. It shows on the HUD once the cartels gain ground.\n\n" +
        $"{Head}Mules: smuggler cargo craft{HeadEnd}\n" +
        "Low-tech craft with no crew, carrying goods only. The cargo may be ordinary contraband, " +
        "toxic heavy metals, drug precursor chemicals, or, rarely, a nuclear warhead.\n" +
        "  •  Track scans the hold.  •  Dispatch recovers it intact.\n" +
        "  •  Intercept may spill the cargo.  •  Ignore lets it be delivered.\n\n" +
        $"{Head}Hazard sites{HeadEnd}\n" +
        "Spilled hazardous cargo leaves a hazard site on the map. It adds Permit Risk every minute " +
        "until the hazmat team contains it (key <b>H</b>).\n\n" +
        $"{Head}Crash sites: the tech race{HeadEnd}\n" +
        "An intercepted Grey, Dark or Green craft sometimes comes down in one piece. Salvagers race you for the wreck: " +
        "a crash site's ring shrinks and its timer counts down until they arrive. Press <b>R</b> to send the recovery team " +
        $"to the most urgent site. It travels {XCon.Recovery.CrashSiteRules.TeamTravelSeconds:0} s, holds the site once there, " +
        $"and needs {XCon.Recovery.CrashSiteRules.RecoverySeconds:0} s to lift the wreck. One site at a time.\n" +
        $"  •  Recovered: Education +{XCon.Recovery.CrashSiteRules.RecoveredEducationGain:0} and +{XCon.Recovery.CrashSiteRules.RecoveredScore} points.\n" +
        $"  •  Lost: the wreck is sold on the black market. Permit Risk rises and you lose {XCon.Recovery.CrashSiteRules.LostScorePenalty} points.\n" +
        "  •  Dark hulls crash most often, Greys least. Harder difficulties bring the salvagers sooner.\n\n" +
        $"{Head}Squad kits{HeadEnd}\n" +
        "Dispatch uses the squad's current kit. Switching takes 20 seconds.\n" +
        "<b>Standard</b>  —  all-rounder.\n" +
        "<b>Hazmat</b>  —  sealed suits: no exposure when recovering hazardous cargo, but weak against hostile crews.\n" +
        "<b>Heavy</b>  —  strong against Grey and Dark crews, but heavy weapons can rupture a hazardous hold.\n" +
        "<b>Recon</b>  —  extra intelligence and Education, but weak against hostile crews.\n\n" +
        $"{Head}The smuggling network{HeadEnd}\n" +
        "Each Mule you deal with gives <b>leads</b> on the people behind them. With enough leads, " +
        "the Norwegian Intelligence Agency (NIA) can identify who receives the shipments, and you decide " +
        "whether to raid them or turn them into an informant. NIA's rule: never sack the spy.";

    private static string ComingLater() =>
        "<i>Ideas for future versions of the game. These are plans, not promises, and may change.</i>\n\n" +
        $"{Head}The X-Con recruits{HeadEnd}\n" +
        "Named squad members, each with a criminal past and the skills that came with it. Ranks, " +
        "promotions and a command hierarchy.\n\n" +
        $"{Head}Bases and research{HeadEnd}\n" +
        "Build and run bases around the world. Research projects that unlock detection systems, " +
        "equipment and new ways to respond.\n\n" +
        $"{Head}Squad missions{HeadEnd}\n" +
        "Take the squad to the crash site yourself: real-time tactical missions with pause to give orders.\n\n" +
        $"{Head}More of the sky{HeadEnd}\n" +
        "  •  More alien factions, alliances and betrayals.\n" +
        "  •  New craft generations, from crewed landers to motherships.\n" +
        "  •  The Lier Basin and the exodus story.\n" +
        "  •  Weather and forecasting that affect detection.\n" +
        "  •  Blackouts: crisis events that hit minds, life, or the whole planet.\n\n" +
        $"{Head}Intelligence and politics{HeadEnd}\n" +
        "A bigger role for the NIA, spies and counter-espionage, and human factions with their own agendas.\n\n" +
        $"{Head}Playing together{HeadEnd}\n" +
        "Co-op missions where each player commands part of the squad.";
}
