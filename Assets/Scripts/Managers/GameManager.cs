using UnityEngine;
using XCon.UI.Boxes;
using XCon.Smuggling;
using XCon.Recovery;
using XCon.Endgame;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    private const string RootName = "GameManager";
    private const float MissionHudWidth = 420f;
    private const float MissionHudMinHeight = 138f;

    public enum StrategicPriority
    {
        Coverage = 1,
        Research = 2,
        Response = 3,
    }

    [Header("Priority")]
    [SerializeField] private StrategicPriority currentPriority = StrategicPriority.Coverage;

    public StrategicPriority CurrentPriority => currentPriority;

    private const string PickPriorityTriggerKey = "thinking/pick_priority";
    private const string WelcomeTriggerKey = "thinking/welcome_intro";
    private const string ArchangelProtocolBriefTriggerKey = "thinking/archangel_protocol/brief";
    private const string ArchangelProtocolEngagedTriggerKey = "thinking/archangel_protocol/engaged";
    private const string ArchangelProtocolDisengagedTriggerKey = "thinking/archangel_protocol/disengaged";
    private const string ExpireStreakWarningTriggerKey = "warning/expire_streak";
    private const string IntroMoodPrefKey = "xcon.intro.moodIndex";
    private const string AutoLoadPriorityPrefKey = "xcon.save.autoload.priority";
    public const string AutoLoadStatePrefKey = "xcon.save.autoload.state";
    private static string BestScorePrefKey => Difficulty.BestScorePrefKey(Difficulty.Active) + GameModes.KeySuffix(GameModes.Active)
        + (GameModes.Active == GameMode.Mission ? MissionLength.KeySuffix(MissionLength.Active) : string.Empty);
    private const string CommanderNamePrefKey = "xcon.player.commanderName";
    private const string SkipReadyScreenOncePrefKey = "xcon.startup.skipReadyScreenOnce"; // Old one-shot skip; cleared on start.
    private const string SkipWelcomeOnPlayAgainPrefKey = "xcon.startup.skipWelcomeOnPlayAgain";
    private const string StartKitPrefKey = "xcon.startup.kit";
    private const string StartFocusPrefKey = "xcon.startup.focus";

    [Header("Player")]
    [SerializeField] private string defaultCommanderName = "Commander";
    [SerializeField] private bool alternateIntroMoodEachSession = true;

    [Header("Startup")]
    [SerializeField] private bool showReadyToPlayScreenOnStart = true;

    private string commanderName = "Commander";

    [Serializable]
    public struct AutoLoadState
    {
        public int priority;
        public float missionElapsedSeconds;
        public int bestScore;
        public float education;
        public float permitRisk;
        public int totalContactsSpawned;
        public int respondedContactsCount;
        public int expiredResponsesCount;
        public int consecutiveExpiredResponsesCount;
        public int muleCargoSpills;
        public int warheadsSeized;
        public int warheadsDelivered;
        public int hazardSitesContained;
        public int regionsContaminated;
        public string networkStateJson;
        public string hazardSitesJson;
        public string crashSitesJson;
        public string setbacksJson;
        public string squadLoadout;
        public int squadExposures;
        public string commanderName;
    }

    [Header("Mission")]
    [SerializeField] private bool enableMissionEndConditions = true;
    // Mission length and miss-streak limit come from the difficulty preset (see Difficulty.cs).
    [Range(10f, 100f)]
    [SerializeField] private float permitRiskFailThreshold = 100f;
    [SerializeField] private bool pauseGameWhenMissionEnds = true;
    [SerializeField] private bool enableConsecutiveExpireFail = true;

    // Endurance and Training have no clock: the mission never ends in victory.
    private static float missionDurationSeconds => GameModes.HasTimeLimit ? MissionLength.ActiveSeconds : float.PositiveInfinity;
    private static int consecutiveExpireFailThreshold => Mathf.Max(1, Difficulty.ActivePreset.ConsecutiveExpireFailThreshold);

    [Header("Narrative")]
    [SerializeField] private bool enableDynamicMoodShiftPosts = true;
    [Range(20f, 95f)]
    [SerializeField] private float moodShiftPermitRiskThreshold = 65f;
    [Range(10f, 80f)]
    [SerializeField] private float moodShiftPermitRiskRecoveryThreshold = 40f;

    [Header("Scoring")]
    [SerializeField] private int responseScoreWeight = 150;
    [SerializeField] private int contactScoreWeight = 25;
    [SerializeField] private int educationScoreWeight = 12;
    [SerializeField] private int missedResponsePenaltyWeight = 90;
    [SerializeField] private int permitRiskPenaltyWeight = 9;
    [SerializeField] private int warheadSeizedBonusWeight = 500;
    [SerializeField] private int cargoSpillPenaltyWeight = 120;
    [SerializeField] private int warheadDeliveredPenaltyWeight = 600;
    [SerializeField] private int hazardSiteContainedBonusWeight = 150;
    [SerializeField] private int regionContaminatedPenaltyWeight = 500;
    [SerializeField] private int squadExposurePenaltyWeight = 100;
    [SerializeField] private float fallbackTimeScoreMultiplier = 0.8f;

    [Header("Medals")]
    [SerializeField] private int bronzeScoreThreshold = 1900;
    [SerializeField] private int silverScoreThreshold = 3150;
    [SerializeField] private int goldScoreThreshold = 4650;

    private float missionElapsedSeconds;
    private bool missionEnded;
    private GameObject missionEndPanel;
    private bool freeOpsMode;
    private ProceduralAudioCuePlayer cuePlayer;
    private UFOManager cachedUfoManager;
    private int bestScore;
    private int lastHighscorePlace; // Place on the local highscore list for the mission that just ended; 0 = not on it.
    private Text missionHudLabel;
    private GameObject missionHudPanel;
    private bool expireStreakWarningIssued;
    private NarrativeMood activeMissionMood = NarrativeMood.Military;
    private GameObject readyToPlayPanel;
    private Toggle readySkipToggle;
    private Button readyDifficultyButton;
    private Button readyModeButton;
    private InputField welcomeNameInput;
    private Button welcomeKitButton;
    private Button welcomeLengthButton;
    private Button welcomeFocusButton;
    private Button welcomeMapButton;
    private Text welcomeInfoLabel;
    private SquadLoadout welcomeKit = SquadLoadout.Standard;
    private bool welcomeHiddenForAbout;
    private Text welcomeRankLabel;
    private bool rankStartBonusPending;
    private int lastMeritEarned;
    private int lastCommendationMerit;
    private int lastMeritLost; // Taken by a shut-down (after rank protection).
    private bool lastEnduranceSurvived;
    private MissionOutcome lastOutcome;
    private readonly List<CommanderCareer.Commendation> lastCommendations = new();
    private CommanderRank lastRankBefore;
    private CommanderRank lastRankAfter;
    private int lastMeritTotal;
    private static bool welcomeRequestedByNewGame;

    /// <summary>True while the welcome panel is up; other UI leaves Esc and the menu alone then.</summary>
    public static bool IsWelcomeOpen { get; private set; }

    /// <summary>The menu's New Game always shows the welcome screen, even when Play Again skips it.</summary>
    public static void RequestWelcomeOnNextStart() => welcomeRequestedByNewGame = true;
    private bool startupWelcomePublished;
    private static bool readyScreenShownThisSession;

    private enum NarrativeMood
    {
        Military = 0,
        Mysterious = 1,
    }

    private readonly struct StartupPost
    {
        public StartupPost(string sourceTag, string title, string body)
        {
            SourceTag = sourceTag;
            Title = title;
            Body = body;
        }

        public string SourceTag { get; }
        public string Title { get; }
        public string Body { get; }
    }

    public string CommanderName => commanderName;
    public float MissionElapsedSeconds => missionElapsedSeconds;
    public int BestScore => bestScore;

    private enum MissionEndReason
    {
        Victory,
        PermitRiskFailure,
        ConsecutiveExpireFailure,
        CriminalDominance,
    }

    private enum MedalTier
    {
        None,
        Bronze,
        Silver,
        Gold,
    }

    private void OnValidate()
    {
        permitRiskFailThreshold = Mathf.Clamp(permitRiskFailThreshold, 10f, 100f);
        moodShiftPermitRiskThreshold = Mathf.Clamp(moodShiftPermitRiskThreshold, 20f, 95f);
        moodShiftPermitRiskRecoveryThreshold = Mathf.Clamp(moodShiftPermitRiskRecoveryThreshold, 10f, 80f);
        if (moodShiftPermitRiskRecoveryThreshold >= moodShiftPermitRiskThreshold)
        {
            moodShiftPermitRiskRecoveryThreshold = Mathf.Max(10f, moodShiftPermitRiskThreshold - 10f);
        }

        responseScoreWeight = Mathf.Max(0, responseScoreWeight);
        contactScoreWeight = Mathf.Max(0, contactScoreWeight);
        educationScoreWeight = Mathf.Max(0, educationScoreWeight);
        missedResponsePenaltyWeight = Mathf.Max(0, missedResponsePenaltyWeight);
        permitRiskPenaltyWeight = Mathf.Max(0, permitRiskPenaltyWeight);
        warheadSeizedBonusWeight = Mathf.Max(0, warheadSeizedBonusWeight);
        cargoSpillPenaltyWeight = Mathf.Max(0, cargoSpillPenaltyWeight);
        warheadDeliveredPenaltyWeight = Mathf.Max(0, warheadDeliveredPenaltyWeight);
        hazardSiteContainedBonusWeight = Mathf.Max(0, hazardSiteContainedBonusWeight);
        regionContaminatedPenaltyWeight = Mathf.Max(0, regionContaminatedPenaltyWeight);
        squadExposurePenaltyWeight = Mathf.Max(0, squadExposurePenaltyWeight);
        fallbackTimeScoreMultiplier = Mathf.Max(0f, fallbackTimeScoreMultiplier);

        bronzeScoreThreshold = Mathf.Max(0, bronzeScoreThreshold);
        silverScoreThreshold = Mathf.Max(bronzeScoreThreshold, silverScoreThreshold);
        goldScoreThreshold = Mathf.Max(silverScoreThreshold, goldScoreThreshold);
    }

    // Builds and the Editor start the same way: the scene's GameManager (with its tuned Inspector values)
    // is used, and a fresh one only gets created after the scene loads if the scene has none.
    // It is not kept across scene loads: New Game, Load and Play Again reload the scene and rely on a
    // fresh GameManager running Start() again.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureExistsAfterSceneLoad()
    {
        if (Instance != null)
        {
            return;
        }

        var existing = UnityEngine.Object.FindAnyObjectByType<GameManager>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }

        var go = new GameObject(RootName);
        go.AddComponent<GameManager>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSessionStatics()
    {
        readyScreenShownThisSession = false;
        welcomeRequestedByNewGame = false;
        IsWelcomeOpen = false;
    }

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    void Start()
    {
        InitializeCommanderIdentity();
        Debug.Log($"GameManager started. Welcome, Commander {commanderName}!");

        ResetRuntimeSessionState();
        Difficulty.LockForMission();
        GameModes.LockForMission();
        MissionLength.LockForMission();
        EnsureMissionConfigIsValid();

        // Ensure the research system exists so other systems can call it.
        if (GetComponent<ResearchManager>() == null)
        {
            gameObject.AddComponent<ResearchManager>();
        }

        // Ensure UFO manager exists so UFO events can publish box messages.
        if (GetComponent<UFOManager>() == null)
        {
            gameObject.AddComponent<UFOManager>();
        }

        cachedUfoManager = GetComponent<UFOManager>();

        if (GetComponent<HazardSiteManager>() == null)
        {
            gameObject.AddComponent<HazardSiteManager>();
        }

        if (GetComponent<CrashSiteManager>() == null)
        {
            gameObject.AddComponent<CrashSiteManager>();
        }

        if (GetComponent<SmugglingNetwork>() == null)
        {
            gameObject.AddComponent<SmugglingNetwork>();
        }

        if (GetComponent<CommandSetbacks>() == null)
        {
            gameObject.AddComponent<CommandSetbacks>();
        }

        // Ensure response-related managers exist.
        if (GetComponent<SquadManager>() == null)
        {
            gameObject.AddComponent<SquadManager>();
        }

        if (GetComponent<BaseManager>() == null)
        {
            gameObject.AddComponent<BaseManager>();
        }

        if (GetComponent<GameMenuController>() == null)
        {
            gameObject.AddComponent<GameMenuController>();
        }

        if (GetComponent<ProceduralAudioCuePlayer>() == null)
        {
            gameObject.AddComponent<ProceduralAudioCuePlayer>();
        }

        cuePlayer = GetComponent<ProceduralAudioCuePlayer>();

        bestScore = PlayerPrefs.GetInt(BestScorePrefKey, 0);
        var loadedSave = TryApplyAutoLoadedState();
        if (!loadedSave)
        {
            ApplyRememberedStartChoices();
        }

        CommanderCareer.SetActiveFromCommander(commanderName);
        // A loaded save already carries its Education; only a new game gets the rank's start bonus.
        rankStartBonusPending = !loadedSave;

        BuildMissionHud();
        RefreshMissionHud();

        PlayerPrefs.DeleteKey(SkipReadyScreenOncePrefKey);

        // Every new game opens on the welcome screen. A loaded save keeps its own choices and goes
        // straight in; Play Again skips it only if the player ticked the box.
        var requestedByNewGame = welcomeRequestedByNewGame;
        welcomeRequestedByNewGame = false;
        var skipOnPlayAgain = PlayerPrefs.GetInt(SkipWelcomeOnPlayAgainPrefKey, 0) == 1;
        var showWelcome = showReadyToPlayScreenOnStart && !loadedSave
            && (requestedByNewGame || !readyScreenShownThisSession || !skipOnPlayAgain);

        if (showWelcome)
        {
            ShowReadyToPlayPanel();
            return;
        }

        BeginOperationalStart();
    }

    private void EnsureMissionConfigIsValid()
    {
        permitRiskFailThreshold = Mathf.Clamp(permitRiskFailThreshold, 10f, 100f);
    }

    private void ResetRuntimeSessionState()
    {
        missionElapsedSeconds = 0f;
        missionEnded = false;
        freeOpsMode = false;
        expireStreakWarningIssued = false;
        activeMissionMood = NarrativeMood.Military;
        startupWelcomePublished = false;

        GameMenuController.SetPaused(false);

        DestroyIfExists("MissionEndCanvas");
        DestroyIfExists("MissionHudCanvas");

        missionEndPanel = null;
        missionHudPanel = null;
        missionHudLabel = null;
        readyToPlayPanel = null;
        readySkipToggle = null;
        readyDifficultyButton = null;
        welcomeNameInput = null;
        welcomeKitButton = null;
        welcomeFocusButton = null;
        welcomeMapButton = null;
        welcomeInfoLabel = null;
        welcomeRankLabel = null;
        welcomeHiddenForAbout = false;
        IsWelcomeOpen = false;
    }

    private void BeginOperationalStart()
    {
        SetBoxCanvasVisible(true);

        if (startupWelcomePublished)
        {
            return;
        }

        startupWelcomePublished = true;
        ApplyRankStartBonuses();
        StartCoroutine(PublishStartupWelcomePrompt());
    }

    private void ApplyRankStartBonuses()
    {
        if (!rankStartBonusPending)
        {
            return;
        }

        rankStartBonusPending = false;
        var ufo = GetComponent<UFOManager>();
        if (ufo != null && CommanderCareer.StartEducationBonus > 0f)
        {
            ufo.AddStartingEducation(CommanderCareer.StartEducationBonus);
        }
    }

    /// <summary>
    /// Training only, for testing ranks: M jumps to the next rank, Shift+M resets the career to
    /// Recruit. Unlike a real promotion, the new rank applies at once.
    /// </summary>
    private void TryHandleMeritTestKey()
    {
        if (!GameModes.IsTraining || GameMenuController.IsTypingInTextField || GameMenuController.IsPaused)
        {
            return;
        }

        var pressed = false;
        var shift = false;
#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.mKey.wasPressedThisFrame)
        {
            pressed = true;
            shift = keyboard.shiftKey.isPressed;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!pressed && Input.GetKeyDown(KeyCode.M))
        {
            pressed = true;
            shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }
#endif
        if (!pressed)
        {
            return;
        }

        var rank = CommanderCareer.ActiveRank;
        string body;
        if (shift)
        {
            CommanderCareer.ResetCareer(commanderName);
            body = "Career reset: Recruit, 0 merit, empty service record and no commendations.";
        }
        else if (CommanderCareer.IsTopRank(rank))
        {
            body = "Already General, the top rank. Shift+M resets the career.";
        }
        else
        {
            var next = CommanderCareer.Next(rank);
            CommanderCareer.SetMerit(commanderName, CommanderCareer.MeritNeeded(next));
            body = $"Now {CommanderCareer.Label(next)}.\nUnlocked: {CommanderCareer.UnlockText(next)}";
        }

        CommanderCareer.SetActiveFromCommander(commanderName);
        body += "\n\nApplies at once. The Captain's Education and the General's briefing come at the start of a game.";

        BoxMessageQueue.Instance?.Publish(new BoxMessage(
            triggerKey: $"training/merit_test/{Time.frameCount}",
            channel: BoxChannel.Info,
            severity: BoxSeverity.Info,
            sourceTag: "Training",
            title: "Rank Test",
            body: body));
    }

    /// <summary>"Sergeant Yngvar": how messages address the player.</summary>
    private string RankedName => $"{CommanderCareer.Label(CommanderCareer.ActiveRank)} {commanderName}";

    private void ShowReadyToPlayPanel()
    {
        if (readyToPlayPanel != null)
        {
            return;
        }

        readyScreenShownThisSession = true;
        IsWelcomeOpen = true;
        GameMenuController.SetPaused(true);

        if (missionHudPanel != null)
        {
            missionHudPanel.SetActive(false);
        }

        SetBoxCanvasVisible(false);

        var canvasGo = new GameObject("ReadyToPlayCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 3000;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        readyToPlayPanel = new GameObject("ReadyToPlayPanel", typeof(Image));
        readyToPlayPanel.transform.SetParent(canvasGo.transform, false);

        var panelImage = readyToPlayPanel.GetComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.9f);

        var panelRect = readyToPlayPanel.GetComponent<RectTransform>();
        // A panel over the bottom of the map, so the world stays visible behind it.
        panelRect.anchorMin = new Vector2(0.5f, 0f);
        panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 30f);
        panelRect.sizeDelta = new Vector2(720f, 734f);

        var parent = readyToPlayPanel.transform;

        var title = CreatePanelLabel(parent, "WelcomeTitle", "X-CON  U.F.O  DEFENCE", 36, new Vector2(0f, -18f));
        title.alignment = TextAnchor.MiddleCenter;
        title.rectTransform.sizeDelta = new Vector2(640f, 48f);

        var subtitle = CreatePanelLabel(parent, "WelcomeSubtitle", "Set up your command, then press Start.", 18, new Vector2(0f, -66f));
        subtitle.alignment = TextAnchor.MiddleCenter;
        subtitle.color = new Color(0.8f, 0.8f, 0.8f, 1f);
        subtitle.rectTransform.sizeDelta = new Vector2(640f, 26f);

        const float firstRowY = -108f;
        const float rowStep = 50f;
        const float RankLineGap = 30f;

        CreateWelcomeRowLabel(parent, "Commander name", firstRowY);
        welcomeNameInput = GameMenuController.CreateInputField(
            parent, "WelcomeNameInput", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(WelcomeControlX, firstRowY - 20f), new Vector2(WelcomeControlWidth, 40f), "Enter commander name");
        welcomeNameInput.characterLimit = 24;
        welcomeNameInput.SetTextWithoutNotify(commanderName);
        welcomeNameInput.onValueChanged.AddListener(_ => RefreshWelcomeRankLine());

        // Rank belongs to the name, so it updates as the name is typed.
        welcomeRankLabel = CreatePanelLabel(parent, "WelcomeRank", string.Empty, 17, new Vector2(WelcomeControlX, firstRowY - 44f));
        welcomeRankLabel.alignment = TextAnchor.MiddleLeft;
        welcomeRankLabel.color = new Color(1f, 0.86f, 0.45f, 1f);
        welcomeRankLabel.rectTransform.sizeDelta = new Vector2(WelcomeControlWidth, 24f);
        RefreshWelcomeRankLine();

        CreateWelcomeRowLabel(parent, "Mode", firstRowY - RankLineGap - rowStep);
        readyModeButton = CreateWelcomeRowButton(parent, "WelcomeModeButton", firstRowY - RankLineGap - rowStep, CycleModeOnReadyPanel);

        CreateWelcomeRowLabel(parent, "Difficulty", firstRowY - RankLineGap - rowStep * 2f);
        readyDifficultyButton = CreateWelcomeRowButton(parent, "WelcomeDifficultyButton", firstRowY - RankLineGap - rowStep * 2f, CycleDifficultyOnReadyPanel);

        CreateWelcomeRowLabel(parent, "Mission length", firstRowY - RankLineGap - rowStep * 3f);
        welcomeLengthButton = CreateWelcomeRowButton(parent, "WelcomeLengthButton", firstRowY - RankLineGap - rowStep * 3f, CycleLengthOnReadyPanel);

        CreateWelcomeRowLabel(parent, "Squad kit", firstRowY - RankLineGap - rowStep * 4f);
        welcomeKitButton = CreateWelcomeRowButton(parent, "WelcomeKitButton", firstRowY - RankLineGap - rowStep * 4f, CycleKitOnReadyPanel);

        CreateWelcomeRowLabel(parent, "Starting focus", firstRowY - RankLineGap - rowStep * 5f);
        welcomeFocusButton = CreateWelcomeRowButton(parent, "WelcomeFocusButton", firstRowY - RankLineGap - rowStep * 5f, CycleFocusOnReadyPanel);

        CreateWelcomeRowLabel(parent, "Map style", firstRowY - RankLineGap - rowStep * 6f);
        welcomeMapButton = CreateWelcomeRowButton(parent, "WelcomeMapButton", firstRowY - RankLineGap - rowStep * 6f, CycleMapOnReadyPanel);

        // Explains whichever choice was changed last, so each option says what it does.
        welcomeInfoLabel = CreatePanelLabel(parent, "WelcomeInfo", string.Empty, 17, new Vector2(0f, -490f));
        welcomeInfoLabel.alignment = TextAnchor.MiddleCenter;
        welcomeInfoLabel.color = new Color(0.55f, 0.9f, 1f, 1f);
        welcomeInfoLabel.rectTransform.sizeDelta = new Vector2(660f, 44f);

        var keys = CreatePanelLabel(parent, "WelcomeKeys",
            "In game:  1-4 respond  ·  Q W E priority  ·  L kit  ·  H hazmat  ·  R recovery  ·  Esc menu", 16, new Vector2(0f, -538f));
        keys.alignment = TextAnchor.MiddleCenter;
        keys.color = new Color(0.8f, 0.8f, 0.8f, 1f);
        keys.rectTransform.sizeDelta = new Vector2(680f, 24f);

        // Crash sites are the newest mechanic and easy to miss, so R gets its own explanation here.
        var recovery = CreatePanelLabel(parent, "WelcomeRecovery",
            "<b>R  Recovery:</b> a shot-down alien craft can crash intact. Press R to send the team\n" +
            $"before salvagers get it: +{XCon.Recovery.CrashSiteRules.RecoveredScore} and Education, or lose it: -{XCon.Recovery.CrashSiteRules.LostScorePenalty} and Permit Risk.",
            15, new Vector2(0f, -564f));
        recovery.alignment = TextAnchor.MiddleCenter;
        recovery.supportRichText = true;
        recovery.color = new Color(0.45f, 0.85f, 1f, 1f);
        recovery.rectTransform.sizeDelta = new Vector2(680f, 40f);

        var howToButton = CreatePanelButton(parent, "WelcomeHowToButton", "How to Play", new Vector2(-262f, -618f), new Vector2(150f, 48f));
        howToButton.onClick.AddListener(() => OpenAboutFromWelcome(AboutContent.HowToPlayTab));
        SetButtonFontSize(howToButton, 18);

        var highscoresButton = CreatePanelButton(parent, "WelcomeHighscoresButton", "Highscores", new Vector2(-102f, -618f), new Vector2(150f, 48f));
        highscoresButton.onClick.AddListener(() => OpenAboutFromWelcome(AboutContent.HighscoresTab));
        SetButtonFontSize(highscoresButton, 18);

        var recordButton = CreatePanelButton(parent, "WelcomeRecordButton", "Service Record", new Vector2(63f, -618f), new Vector2(160f, 48f));
        recordButton.onClick.AddListener(() => OpenAboutFromWelcome(AboutContent.ServiceRecordTab));
        SetButtonFontSize(recordButton, 18);

        var startButton = CreatePanelButton(parent, "WelcomeStartButton", "START", new Vector2(248f, -618f), new Vector2(190f, 48f));
        startButton.onClick.AddListener(ConfirmReadyToPlay);
        startButton.GetComponent<Image>().color = new Color(0.55f, 0.95f, 0.6f, 1f);

        readySkipToggle = CreatePanelToggle(parent, "WelcomeSkipToggle", "Skip this screen on Play Again", new Vector2(0f, -684f), new Vector2(320f, 28f));
        readySkipToggle.SetIsOnWithoutNotify(PlayerPrefs.GetInt(SkipWelcomeOnPlayAgainPrefKey, 0) == 1);
        readySkipToggle.onValueChanged.AddListener(OnReadySkipNextTimeChanged);

        RefreshWelcomeLabels();
        SetWelcomeInfo($"Mode: {GameModes.ShortDescription(GameModes.Active)}");
    }

    private const float WelcomeControlX = 100f;
    private const float WelcomeControlWidth = 400f;

    private static void CreateWelcomeRowLabel(Transform parent, string text, float rowY)
    {
        var label = CreatePanelLabel(parent, $"WelcomeLabel_{text}", text, 20, new Vector2(-215f, rowY));
        label.alignment = TextAnchor.MiddleLeft;
        label.rectTransform.sizeDelta = new Vector2(220f, 40f);
    }

    private static Button CreateWelcomeRowButton(Transform parent, string name, float rowY, UnityEngine.Events.UnityAction onClick)
    {
        var button = CreatePanelButton(parent, name, string.Empty, new Vector2(WelcomeControlX, rowY), new Vector2(WelcomeControlWidth, 40f));
        button.onClick.AddListener(onClick);
        SetButtonFontSize(button, 19);
        return button;
    }

    private static void SetButtonFontSize(Button button, int size)
    {
        var label = button != null ? button.GetComponentInChildren<Text>() : null;
        if (label != null)
        {
            label.fontSize = size;
        }
    }

    private void RefreshWelcomeRankLine()
    {
        if (welcomeRankLabel == null)
        {
            return;
        }

        var typed = welcomeNameInput != null ? welcomeNameInput.text : commanderName;
        var name = string.IsNullOrWhiteSpace(typed) ? defaultCommanderName : typed.Trim();
        var merit = CommanderCareer.LoadMerit(name);
        CommanderCareer.ViewedCommander = name;
        welcomeRankLabel.text = $"Rank: {CommanderCareer.Label(CommanderCareer.RankFor(merit))}  ·  {CommanderCareer.ProgressText(merit)}";
    }

    private void SetWelcomeInfo(string text)
    {
        if (welcomeInfoLabel != null)
        {
            welcomeInfoLabel.text = text;
        }
    }

    private void RefreshWelcomeLabels()
    {
        var preset = Difficulty.ActivePreset;
        SetButtonLabel(readyModeButton, $"{GameModes.Label(GameModes.Active)}  ›");
        SetButtonLabel(readyDifficultyButton, $"{preset.Label}  ›");
        SetButtonLabel(welcomeLengthButton, GameModes.HasTimeLimit
            ? $"{MissionLength.Label(MissionLength.Active, Difficulty.Active)}  ›"
            : "No clock in this mode");
        if (welcomeLengthButton != null)
        {
            welcomeLengthButton.interactable = GameModes.HasTimeLimit;
        }
        SetButtonLabel(welcomeKitButton, $"{SquadLoadoutRules.Label(welcomeKit)}  ›");
        SetButtonLabel(welcomeFocusButton, $"{currentPriority}  ›");
        SetButtonLabel(welcomeMapButton, $"{GameMenuController.MapStyleLabel(GameMenuController.CurrentMapStyleIndex())}  ›");
    }

    private static string FocusDescription(StrategicPriority priority) => priority switch
    {
        StrategicPriority.Coverage => "Coverage: watch more of the sky. More contacts, more chances to score.",
        StrategicPriority.Research => "Research: fewer contacts, and Education grows much faster.",
        _ => "Response: more time to answer, and outcomes raise less Permit Risk.",
    };

    /// <summary>The mission has not started yet on this panel, so the change applies right away.</summary>
    private void CycleModeOnReadyPanel()
    {
        GameModes.SetSelected(GameModes.Next(GameModes.Active));
        GameModes.LockForMission();
        bestScore = PlayerPrefs.GetInt(BestScorePrefKey, 0);
        RefreshWelcomeLabels();
        RefreshMissionHud();
        SetWelcomeInfo($"Mode: {GameModes.ShortDescription(GameModes.Active)}");
    }

    private void CycleDifficultyOnReadyPanel()
    {
        Difficulty.SetSelected(Difficulty.Next(Difficulty.Active));
        Difficulty.LockForMission();
        bestScore = PlayerPrefs.GetInt(BestScorePrefKey, 0);
        RefreshWelcomeLabels();
        RefreshMissionHud();
        var preset = Difficulty.ActivePreset;
        var chances = XCon.Endgame.SetbackRules.AllowedFor(Difficulty.Active);
        SetWelcomeInfo($"Difficulty: {preset.Label}. Score x{preset.ScoreMultiplier:0.##}. " +
                       (chances == 0 ? "No reprieves." : chances == 1 ? "1 reprieve." : $"{chances} reprieves."));
    }

    private void CycleLengthOnReadyPanel()
    {
        MissionLength.SetSelected(MissionLength.Next(MissionLength.Active));
        MissionLength.LockForMission();
        bestScore = PlayerPrefs.GetInt(BestScorePrefKey, 0);
        RefreshWelcomeLabels();
        RefreshMissionHud();
        SetWelcomeInfo(MissionLength.Active == MissionLengthOption.Standard
            ? "Mission length: the difficulty's standard length."
            : $"{MissionLength.MinutesFor(MissionLength.Active, Difficulty.Active)} min. Contacts slowly speed up after the standard length.\nMedals need higher scores; long games have their own highscores.");
    }

    private void CycleKitOnReadyPanel()
    {
        welcomeKit = SquadLoadoutRules.Next(welcomeKit);
        PlayerPrefs.SetString(StartKitPrefKey, welcomeKit.ToString());
        RefreshWelcomeLabels();
        SetWelcomeInfo($"{SquadLoadoutRules.Label(welcomeKit)}: {SquadLoadoutRules.Summary(welcomeKit)}\nPress L in game to refit.");
    }

    private void CycleFocusOnReadyPanel()
    {
        // Values run 1..3 (Coverage, Research, Response), so wrap from 3 back to 1.
        var next = (StrategicPriority)(((int)currentPriority % 3) + 1);
        SetPriority(next, publishFeedback: false);
        PlayerPrefs.SetInt(StartFocusPrefKey, (int)next);
        RefreshWelcomeLabels();
        SetWelcomeInfo($"{FocusDescription(next)}\nChange it any time with Q W E.");
    }

    private void CycleMapOnReadyPanel()
    {
        GameMenuController.CycleMapStyle();
        RefreshWelcomeLabels();
        SetWelcomeInfo("Map style: how the world map is drawn. No effect on play.");
    }

    // The About window and the game menu live on the menu canvas, which draws under this panel,
    // so the panel steps aside while either is open and comes back when both close (see Update).
    private void OpenAboutFromWelcome(int tab)
    {
        if (readyToPlayPanel != null && GameMenuController.OpenAboutWindow(tab))
        {
            HideWelcomeForOverlay();
        }
    }

    /// <summary>Hide the welcome panel while the menu or About window is shown over the map.</summary>
    public void HideWelcomeForOverlay()
    {
        if (readyToPlayPanel == null)
        {
            return;
        }

        readyToPlayPanel.transform.parent.gameObject.SetActive(false);
        welcomeHiddenForAbout = true;
    }

    private void RestoreWelcomeAfterAbout()
    {
        if (!welcomeHiddenForAbout || GameMenuController.IsAboutOpen || GameMenuController.IsMenuOpen)
        {
            return;
        }

        welcomeHiddenForAbout = false;
        if (readyToPlayPanel != null)
        {
            readyToPlayPanel.transform.parent.gameObject.SetActive(true);
        }
    }

    /// <summary>Kit and starting focus from the last welcome screen carry over to the next game.</summary>
    private void ApplyRememberedStartChoices()
    {
        welcomeKit = SquadLoadout.Standard;
        var storedKit = PlayerPrefs.GetString(StartKitPrefKey, string.Empty);
        if (!string.IsNullOrEmpty(storedKit) && Enum.TryParse(storedKit, out SquadLoadout parsedKit))
        {
            welcomeKit = parsedKit;
        }

        var squad = GetComponent<SquadManager>();
        if (squad != null)
        {
            squad.SetLoadoutBeforeMission(welcomeKit);
        }

        var focus = PlayerPrefs.GetInt(StartFocusPrefKey, (int)StrategicPriority.Coverage);
        if (focus < (int)StrategicPriority.Coverage || focus > (int)StrategicPriority.Response)
        {
            focus = (int)StrategicPriority.Coverage;
        }

        SetPriority((StrategicPriority)focus, publishFeedback: false);
    }

    private void OnReadySkipNextTimeChanged(bool isOn)
    {
        PlayerPrefs.SetInt(SkipWelcomeOnPlayAgainPrefKey, isOn ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void ConfirmReadyToPlay()
    {
        if (readyToPlayPanel != null)
        {
            if (welcomeNameInput != null)
            {
                // An empty name falls back to the default, so Start is never blocked.
                SetCommanderName(welcomeNameInput.text, persist: true);
            }

            CommanderCareer.SetActiveFromCommander(commanderName);

            var squad = GetComponent<SquadManager>();
            if (squad != null)
            {
                squad.SetLoadoutBeforeMission(welcomeKit);
            }

            if (readySkipToggle != null)
            {
                readySkipToggle.onValueChanged.RemoveListener(OnReadySkipNextTimeChanged);
                readySkipToggle = null;
            }

            var canvas = readyToPlayPanel.transform.parent != null
                ? readyToPlayPanel.transform.parent.gameObject
                : readyToPlayPanel;
            Destroy(canvas);
            readyToPlayPanel = null;
        }

        IsWelcomeOpen = false;
        welcomeHiddenForAbout = false;
        PlayerPrefs.Save();

        GameMenuController.SetPaused(false);

        if (missionHudPanel != null && !missionEnded)
        {
            missionHudPanel.SetActive(true);
        }

        SetBoxCanvasVisible(true);

        BeginOperationalStart();
    }

    private static void SetButtonLabel(Button button, string text)
    {
        var label = button != null ? button.GetComponentInChildren<Text>() : null;
        if (label != null)
        {
            label.text = text;
        }
    }

    private static void SetBoxCanvasVisible(bool visible)
    {
        var canvases = Resources.FindObjectsOfTypeAll<Canvas>();
        if (canvases == null || canvases.Length == 0)
        {
            return;
        }

        for (var i = 0; i < canvases.Length; i++)
        {
            var canvas = canvases[i];
            if (canvas == null)
            {
                continue;
            }

            var go = canvas.gameObject;
            if (go == null || go.name != "BoxCanvas")
            {
                continue;
            }

            go.SetActive(visible);
            return;
        }
    }

    private static Toggle CreatePanelToggle(Transform parent, string name, string label, Vector2 anchoredPosition, Vector2 size)
    {
        var go = new GameObject(name, typeof(Toggle));
        go.transform.SetParent(parent, false);

        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        var toggle = go.GetComponent<Toggle>();

        var bg = new GameObject("Background", typeof(Image));
        bg.transform.SetParent(go.transform, false);
        var bgRect = bg.GetComponent<RectTransform>();
        bgRect.anchorMin = new Vector2(0f, 0.5f);
        bgRect.anchorMax = new Vector2(0f, 0.5f);
        bgRect.pivot = new Vector2(0f, 0.5f);
        bgRect.anchoredPosition = Vector2.zero;
        bgRect.sizeDelta = new Vector2(22f, 22f);
        var bgImage = bg.GetComponent<Image>();
        bgImage.color = new Color(1f, 1f, 1f, 0.92f);

        var check = new GameObject("Checkmark", typeof(Image));
        check.transform.SetParent(bg.transform, false);
        var checkRect = check.GetComponent<RectTransform>();
        checkRect.anchorMin = new Vector2(0.5f, 0.5f);
        checkRect.anchorMax = new Vector2(0.5f, 0.5f);
        checkRect.pivot = new Vector2(0.5f, 0.5f);
        checkRect.anchoredPosition = Vector2.zero;
        checkRect.sizeDelta = new Vector2(14f, 14f);
        var checkImage = check.GetComponent<Image>();
        checkImage.color = new Color(0.2f, 0.85f, 0.3f, 1f);

        var labelGo = new GameObject("Label", typeof(Text));
        labelGo.transform.SetParent(go.transform, false);
        var labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 0f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.offsetMin = new Vector2(30f, 0f);
        labelRect.offsetMax = Vector2.zero;

        var labelText = labelGo.GetComponent<Text>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        labelText.font = font;
        labelText.fontSize = 18;
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.color = Color.white;
        labelText.text = label;

        toggle.graphic = checkImage;
        toggle.targetGraphic = bgImage;
        return toggle;
    }

    private static void DestroyIfExists(string objectName)
    {
        var go = GameObject.Find(objectName);
        if (go == null)
        {
            return;
        }

        Destroy(go);
    }

    private bool TryApplyAutoLoadedPriority()
    {
        if (!PlayerPrefs.HasKey(AutoLoadPriorityPrefKey))
        {
            return false;
        }

        var raw = PlayerPrefs.GetInt(AutoLoadPriorityPrefKey, (int)StrategicPriority.Coverage);
        PlayerPrefs.DeleteKey(AutoLoadPriorityPrefKey);
        PlayerPrefs.Save();

        if (raw < (int)StrategicPriority.Coverage || raw > (int)StrategicPriority.Response)
        {
            raw = (int)StrategicPriority.Coverage;
        }

        SetPriority((StrategicPriority)raw, publishFeedback: true);
        return true;
    }

    /// <summary>Applies a game loaded from the save slot. Returns true if there was one.</summary>
    private bool TryApplyAutoLoadedState()
    {
        if (PlayerPrefs.HasKey(AutoLoadStatePrefKey))
        {
            var json = PlayerPrefs.GetString(AutoLoadStatePrefKey, string.Empty);
            PlayerPrefs.DeleteKey(AutoLoadStatePrefKey);
            PlayerPrefs.Save();

            if (!string.IsNullOrWhiteSpace(json))
            {
                var state = JsonUtility.FromJson<AutoLoadState>(json);
                ApplyAutoLoadState(state);
                return true;
            }
        }

        // Backward compatibility for older save data that only carried priority.
        return TryApplyAutoLoadedPriority();
    }

    private void ApplyAutoLoadState(AutoLoadState state)
    {
        if (!string.IsNullOrWhiteSpace(state.commanderName))
        {
            SetCommanderName(state.commanderName, persist: true);
        }

        var rawPriority = state.priority;
        if (rawPriority < (int)StrategicPriority.Coverage || rawPriority > (int)StrategicPriority.Response)
        {
            rawPriority = (int)StrategicPriority.Coverage;
        }

        SetPriority((StrategicPriority)rawPriority, publishFeedback: false);

        missionElapsedSeconds = Mathf.Max(0f, state.missionElapsedSeconds);
        bestScore = Mathf.Max(bestScore, state.bestScore);
        PlayerPrefs.SetInt(BestScorePrefKey, bestScore);
        PlayerPrefs.Save();

        if (cachedUfoManager != null)
        {
            cachedUfoManager.ApplyPersistentState(
                state.education,
                state.permitRisk,
                state.totalContactsSpawned,
                state.respondedContactsCount,
                state.expiredResponsesCount,
                state.consecutiveExpiredResponsesCount);
            cachedUfoManager.ApplyMuleCargoState(
                state.muleCargoSpills,
                state.warheadsSeized,
                state.warheadsDelivered);
        }

        var hazardSites = GetHazardSites();
        if (hazardSites != null)
        {
            hazardSites.ApplyPersistentState(state.hazardSitesContained, state.regionsContaminated);
            hazardSites.ImportOpenSitesJson(state.hazardSitesJson);
        }

        var network = GetSmugglingNetwork();
        if (network != null)
        {
            network.ImportStateJson(state.networkStateJson);
        }

        GetCrashSites()?.ImportStateJson(state.crashSitesJson);
        GetSetbacks()?.ImportStateJson(state.setbacksJson);

        var squad = GetSquad();
        if (squad != null)
        {
            squad.ApplyPersistentState(state.squadLoadout, state.squadExposures);
        }
    }

    public void SetCommanderName(string name, bool persist)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? defaultCommanderName : name.Trim();
        commanderName = trimmed;
        CommanderCareer.ViewedCommander = trimmed;

        if (!persist)
        {
            return;
        }

        PlayerPrefs.SetString(CommanderNamePrefKey, commanderName);
        PlayerPrefs.Save();
    }

    private void InitializeCommanderIdentity()
    {
        var stored = PlayerPrefs.GetString(CommanderNamePrefKey, string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(stored))
        {
            commanderName = stored;
            return;
        }

        var osName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(osName))
        {
            SetCommanderName(osName, persist: true);
            return;
        }

        SetCommanderName(defaultCommanderName, persist: true);
    }

    private IEnumerator PublishStartupWelcomePrompt()
    {
        // Box system bootstraps at runtime; wait briefly to ensure queue availability.
        var timeoutAt = Time.realtimeSinceStartup + 2f;
        BoxMessageQueue queue = null;
        while (Time.realtimeSinceStartup < timeoutAt)
        {
            queue = BoxMessageQueue.Instance != null
                ? BoxMessageQueue.Instance
                : UnityEngine.Object.FindAnyObjectByType<BoxMessageQueue>();

            if (queue != null)
            {
                break;
            }

            yield return null;
        }

        if (queue == null)
        {
            yield break;
        }

        var primaryMood = ResolveStartupMood();
        var secondaryMood = primaryMood == NarrativeMood.Military
            ? NarrativeMood.Mysterious
            : NarrativeMood.Military;

        var welcomePost = BuildWelcomePost(primaryMood);
        var behaviorPost = BuildArchangelProtocolBriefPost(secondaryMood);

        queue.Publish(new BoxMessage(
            triggerKey: WelcomeTriggerKey,
            channel: BoxChannel.Thinking,
            severity: BoxSeverity.Info,
            sourceTag: welcomePost.SourceTag,
            title: welcomePost.Title,
            body: welcomePost.Body));

        queue.Publish(new BoxMessage(
            triggerKey: ArchangelProtocolBriefTriggerKey,
            channel: BoxChannel.Thinking,
            severity: BoxSeverity.Info,
            sourceTag: behaviorPost.SourceTag,
            title: behaviorPost.Title,
            body: behaviorPost.Body));
    }

    private NarrativeMood ResolveStartupMood()
    {
        if (!alternateIntroMoodEachSession)
        {
            return NarrativeMood.Military;
        }

        var stored = PlayerPrefs.GetInt(IntroMoodPrefKey, 0);
        var mood = stored == 1 ? NarrativeMood.Mysterious : NarrativeMood.Military;

        var next = mood == NarrativeMood.Military ? 1 : 0;
        PlayerPrefs.SetInt(IntroMoodPrefKey, next);
        PlayerPrefs.Save();

        return mood;
    }

    private StartupPost BuildWelcomePost(NarrativeMood mood)
    {
        if (mood == NarrativeMood.Mysterious)
        {
            return new StartupPost(
                sourceTag: "Whisper",
                title: $"Welcome Back, {RankedName}",
                body:
                    $"The sky is speaking again, {RankedName}.\n" +
                    "Signals hide intent; your choices reveal it.\n\n" +
                    "Core controls:\n" +
                    "Q W E: Strategic Priority (Coverage / Research / Response)\n" +
                    "1-4: Contact Response (Ignore / Track / Intercept / Dispatch)\n" +
                    "H: Send the hazmat team to the oldest hazard site (left when a Mule spills cargo)\n" +
                    "L: Change the squad kit used by Dispatch (Standard / Hazmat / Heavy / Recon)\n" +
                    "Box Feed: Read 'Archangel Protocol Brief' posts for live intent clues\n" +
                    "Esc: Dismiss non-interactive messages\n\n" +
                    "Choose a priority. The pattern will answer.");
        }

        return new StartupPost(
            sourceTag: "Commander",
            title: $"Welcome, {RankedName}",
            body:
                $"Welcome to X-Con U.F.O Defence, {RankedName}.\n" +
                "Your mission is to detect contacts, assess incidents, and choose the right response before threats escalate.\n\n" +
                "Core controls:\n" +
                "Q W E: Strategic Priority (Coverage / Research / Response)\n" +
                "1-4: Contact Response (Ignore / Track / Intercept / Dispatch)\n" +
                "H: Send the hazmat team to the oldest hazard site (left when a Mule spills cargo)\n" +
                "L: Change the squad kit used by Dispatch (Standard / Hazmat / Heavy / Recon)\n" +
                "Box Feed: Read 'Archangel Protocol Brief' posts for live intent clues\n" +
                "Esc: Dismiss non-interactive messages\n\n" +
                "Start by selecting your Strategic Priority. Good luck.");
    }

    private static StartupPost BuildArchangelProtocolBriefPost(NarrativeMood mood)
    {
        if (CommanderCareer.IsGeneral)
        {
            return new StartupPost(
                sourceTag: mood == NarrativeMood.Mysterious ? "Signals" : "Intelligence",
                title: "Archangel Protocol Brief",
                body:
                    "General. You have read these patterns longer than most of us have been reading them.\n" +
                    "No doctrine today, only the board:\n" +
                    "- Grey contacts probe and misdirect. You know their tells.\n" +
                    "- Dark contacts bring tempo. Meet it early.\n" +
                    "- Solo crews are rarely what they first appear.\n\n" +
                    "The decisions are yours, as they have been for a long time.");
        }

        if (mood == NarrativeMood.Mysterious)
        {
            return new StartupPost(
                sourceTag: "Signals",
                title: "Archangel Protocol Brief",
                body:
                    "Tone shift detected. Read behavior, not noise.\n" +
                    "- Grey contact patterns usually mask intent through probes and misdirection.\n" +
                    "- Dark patterns indicate pressure, tempo, and likely escalation.\n" +
                    "- Solo signatures often lower immediate threat, but never zero.\n\n" +
                    "Respond by confidence:\n" +
                    "1) Track uncertainty.\n" +
                    "2) Intercept hostile momentum.\n" +
                    "3) Dispatch only when civilian risk is immediate.");
        }

        return new StartupPost(
            sourceTag: "Intelligence",
            title: "Archangel Protocol Brief",
            body:
                "Use behavior posts to infer intent before committing assets.\n" +
                "- Grey activity often probes, misdirects, or observes.\n" +
                "- Dark activity is high-risk; expect escalation pressure.\n" +
                "- Solo crew estimate usually means lower immediate threat.\n\n" +
                "Action guide:\n" +
                "1) Track when confidence is low.\n" +
                "2) Intercept when behavior trends hostile.\n" +
                "3) Dispatch when risk to civilians is immediate.");
    }

    private void Update()
    {
        RestoreWelcomeAfterAbout();
        TickMissionState();
        RefreshMissionHud();

        if (missionEnded || IsWelcomeOpen)
        {
            return;
        }

        TryHandleMeritTestKey();

        var queue = BoxMessageQueue.Instance;
        if (queue == null)
        {
            return;
        }

        if (!TryGetPriorityChoice(out var choice))
        {
            return;
        }

        SetPriority(choice, publishFeedback: true);
    }

    public void SetPriority(StrategicPriority choice, bool publishFeedback)
    {
        currentPriority = choice;

        if (!publishFeedback)
        {
            return;
        }

        var body = BuildPriorityPromptBody(choice);

        var queue = BoxMessageQueue.Instance;
        if (queue == null)
        {
            return;
        }

        // If the priority box is still showing or queued, update it in place. Otherwise show it
        // again, even if it was shown a moment ago (the queue normally drops repeats within seconds).
        if (queue.UpdateBody(PickPriorityTriggerKey, body) > 0)
        {
            return;
        }

        queue.ForgetRecentPublish(PickPriorityTriggerKey);
        queue.Publish(new BoxMessage(
            triggerKey: PickPriorityTriggerKey,
            channel: BoxChannel.Thinking,
            severity: BoxSeverity.Info,
            sourceTag: "Commander",
            title: "Strategic Priority Updated",
            body: body));
    }

    /// <summary>Text for the Strategic Priority box, always naming the priority in effect.</summary>
    public static string BuildPriorityPromptBody(StrategicPriority current)
    {
        return $"Strategic Priority (press anytime):\nQ) Coverage\nW) Research\nE) Response\n\nCurrent: {current}\n\nTip: Use 1-4 on active contact prompts to choose response.";
    }

    public static string BuildPriorityPromptBody()
    {
        return BuildPriorityPromptBody(Instance != null ? Instance.CurrentPriority : StrategicPriority.Coverage);
    }

    private static bool TryGetPriorityChoice(out StrategicPriority choice)
    {
        choice = default;
        if (GameMenuController.IsTypingInTextField)
        {
            return false;
        }

#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {

            // Q/W/E only: 1-4 belong to contact responses, so they must not also change the priority.
            if (keyboard.qKey.wasPressedThisFrame) { choice = StrategicPriority.Coverage; return true; }
            if (keyboard.wKey.wasPressedThisFrame) { choice = StrategicPriority.Research; return true; }
            if (keyboard.eKey.wasPressedThisFrame) { choice = StrategicPriority.Response; return true; }
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Q)) { choice = StrategicPriority.Coverage; return true; }
        if (Input.GetKeyDown(KeyCode.W)) { choice = StrategicPriority.Research; return true; }
        if (Input.GetKeyDown(KeyCode.E)) { choice = StrategicPriority.Response; return true; }
#endif

        return false;
    }

    private void TickMissionState()
    {
        if (!enableMissionEndConditions || missionEnded || freeOpsMode)
        {
            return;
        }

        if (missionDurationSeconds < 1f)
        {
            return;
        }

        if (!GameMenuController.IsPaused)
        {
            missionElapsedSeconds += Time.unscaledDeltaTime;
        }

        if (GameModes.IsTraining)
        {
            return;
        }

        var ufo = cachedUfoManager != null ? cachedUfoManager : GetComponent<UFOManager>();
        cachedUfoManager = ufo;
        EvaluateDynamicMoodShift(ufo);

        // A broken meter costs a reprieve if one is left (see CommandSetbacks); otherwise the run ends.
        if (ufo != null && ufo.PermitRisk >= permitRiskFailThreshold)
        {
            if (!TryAbsorbSetback(SetbackKind.Political))
            {
                EndMission(MissionEndReason.PermitRiskFailure, ufo);
            }

            return;
        }

        var network = GetSmugglingNetwork();
        if (network != null && network.CartelPower >= NetworkRules.CartelPowerMax)
        {
            if (!TryAbsorbSetback(SetbackKind.Criminal))
            {
                EndMission(MissionEndReason.CriminalDominance, ufo);
            }

            return;
        }

        if (ufo != null && enableConsecutiveExpireFail)
        {
            var streak = ufo.ConsecutiveExpiredResponsesCount;
            var warningAt = Mathf.Max(1, consecutiveExpireFailThreshold - 1);

            if (consecutiveExpireFailThreshold > 1 && streak >= warningAt && streak < consecutiveExpireFailThreshold)
            {
                if (!expireStreakWarningIssued)
                {
                    PublishExpireStreakWarning(streak, consecutiveExpireFailThreshold);
                    cuePlayer?.PlayExpireStreakWarning();
                    expireStreakWarningIssued = true;
                }
            }
            else if (streak < warningAt)
            {
                expireStreakWarningIssued = false;
            }

            if (streak >= consecutiveExpireFailThreshold)
            {
                if (TryAbsorbSetback(SetbackKind.Tempo))
                {
                    expireStreakWarningIssued = false;
                }
                else
                {
                    EndMission(MissionEndReason.ConsecutiveExpireFailure, ufo);
                }

                return;
            }
        }

        if (missionElapsedSeconds >= missionDurationSeconds)
        {
            EndMission(MissionEndReason.Victory, ufo);
        }
    }

    private void EvaluateDynamicMoodShift(UFOManager ufo)
    {
        if (!enableDynamicMoodShiftPosts || missionEnded || ufo == null)
        {
            return;
        }

        var warningAt = Mathf.Max(1, consecutiveExpireFailThreshold - 1);
        var hasStreakPressure = enableConsecutiveExpireFail
            && consecutiveExpireFailThreshold > 1
            && ufo.ConsecutiveExpiredResponsesCount >= warningAt;
        var hasRiskPressure = ufo.PermitRisk >= moodShiftPermitRiskThreshold;
        var shouldGoMysterious = hasRiskPressure || hasStreakPressure;

        var recoveredRisk = ufo.PermitRisk <= moodShiftPermitRiskRecoveryThreshold;
        var recoveredStreak = !enableConsecutiveExpireFail || ufo.ConsecutiveExpiredResponsesCount <= 0;
        var shouldReturnMilitary = recoveredRisk && recoveredStreak;

        if (activeMissionMood == NarrativeMood.Military && shouldGoMysterious)
        {
            activeMissionMood = NarrativeMood.Mysterious;
            PublishMoodShiftMysterious(ufo);
            return;
        }

        if (activeMissionMood == NarrativeMood.Mysterious && shouldReturnMilitary)
        {
            activeMissionMood = NarrativeMood.Military;
            PublishMoodShiftMilitary(ufo);
        }
    }

    private void PublishMoodShiftMysterious(UFOManager ufo)
    {
        var queue = BoxMessageQueue.Instance != null
            ? BoxMessageQueue.Instance
            : UnityEngine.Object.FindAnyObjectByType<BoxMessageQueue>();
        if (queue == null)
        {
            return;
        }

        var permitRisk = Mathf.RoundToInt(ufo.PermitRisk);
        var streak = ufo.ConsecutiveExpiredResponsesCount;
        queue.Publish(new BoxMessage(
            triggerKey: ArchangelProtocolEngagedTriggerKey,
            channel: BoxChannel.Thinking,
            severity: BoxSeverity.Warn,
            sourceTag: "Archangel",
            title: "Archangel Protocol Engaged",
            body:
                $"Pressure pattern rising: PermitRisk {permitRisk}. Miss streak {streak}.\n" +
                "Do not chase every signal. Track uncertainty, then cut only confirmed threats."));
        cuePlayer?.PlayMoodShiftMysterious();
    }

    private void PublishMoodShiftMilitary(UFOManager ufo)
    {
        var queue = BoxMessageQueue.Instance != null
            ? BoxMessageQueue.Instance
            : UnityEngine.Object.FindAnyObjectByType<BoxMessageQueue>();
        if (queue == null)
        {
            return;
        }

        var permitRisk = Mathf.RoundToInt(ufo.PermitRisk);
        queue.Publish(new BoxMessage(
            triggerKey: ArchangelProtocolDisengagedTriggerKey,
            channel: BoxChannel.Thinking,
            severity: BoxSeverity.Info,
            sourceTag: "Operations",
            title: "Archangel Protocol Stand Down",
            body:
                $"Pressure easing: PermitRisk {permitRisk}.\n" +
                "Maintain discipline. Resume standard response doctrine and preserve readiness."));
        cuePlayer?.PlayMoodShiftMilitary();
    }

    // Playtest helpers: right-click the GameManager component in the Inspector during Play mode.
    private bool TryAbsorbSetback(SetbackKind kind)
    {
        var setbacks = GetSetbacks();
        if (setbacks == null || !setbacks.TryAbsorb(kind, missionElapsedSeconds))
        {
            return false;
        }

        cuePlayer?.PlayExpireStreakWarning();
        RefreshMissionHud();
        return true;
    }

    private CommandSetbacks GetSetbacks()
    {
        return CommandSetbacks.Instance != null ? CommandSetbacks.Instance : GetComponent<CommandSetbacks>();
    }

    [ContextMenu("Debug/End Mission Now (Victory)")]
    private void DebugEndMissionVictory() => EndMission(MissionEndReason.Victory, GetComponent<UFOManager>());

    [ContextMenu("Debug/End Mission Now (Permit Risk Failure)")]
    private void DebugEndMissionFailure() => EndMission(MissionEndReason.PermitRiskFailure, GetComponent<UFOManager>());

    // Push a meter to its limit, to test setbacks (a reprieve if one is left, otherwise the run ends).
    [ContextMenu("Debug/Break Permit Risk")]
    private void DebugBreakPermitRisk() => GetComponent<UFOManager>()?.AddPermitRiskFromHazard(200f);

    [ContextMenu("Debug/Break Cartel Power")]
    private void DebugBreakCartelPower() => GetSmugglingNetwork()?.AddCartelPower(200f);

    private void EndMission(MissionEndReason reason, UFOManager ufo)
    {
        if (missionEnded)
        {
            return;
        }

        missionEnded = true;

        Debug.Log($"[Mission] Ended: {reason}. elapsed={missionElapsedSeconds:0.00}s duration={missionDurationSeconds:0.00}s permitRisk={(ufo != null ? ufo.PermitRisk : -1f):0.0} threshold={permitRiskFailThreshold:0.0}");

        if (ufo != null)
        {
            ufo.CancelPendingResponse();
        }

        if (pauseGameWhenMissionEnds)
        {
            GameMenuController.SetPaused(true);
        }

        var score = CalculateMissionScore(ufo);
        var isNewBest = !GameModes.IsTraining && score > bestScore;
        if (isNewBest)
        {
            bestScore = score;
            PlayerPrefs.SetInt(BestScorePrefKey, bestScore);
            PlayerPrefs.Save();
        }

        var medalTier = GetMedalTier(score);
        lastOutcome = ClassifyOutcome(reason, ufo);
        Debug.Log($"[Mission] Outcome: {lastOutcome.Key}");
        AwardCareerMerit(reason, ufo, score, medalTier);
        lastHighscorePlace = GameModes.IsTraining ? 0 : HighscoreTable.Submit(GameModes.Active, Difficulty.Active, MissionLength.Active, new HighscoreTable.Entry
        {
            name = commanderName,
            rank = CommanderCareer.Label(CommanderCareer.ActiveRank),
            score = score,
            medal = medalTier == MedalTier.None ? string.Empty : medalTier.ToString(),
            victory = reason == MissionEndReason.Victory,
            outcome = lastOutcome.Key,
            seconds = Mathf.FloorToInt(missionElapsedSeconds),
            dateUtc = DateTime.UtcNow.ToString("o"),
        });

        if (cuePlayer != null)
        {
            if (reason == MissionEndReason.Victory)
            {
                cuePlayer.PlayMissionVictory();
            }
            else
            {
                cuePlayer.PlayMissionFailure();
            }

            cuePlayer.PlayMedalAward((int)medalTier);
        }

        if (missionHudPanel != null)
        {
            missionHudPanel.SetActive(false);
        }

        ShowMissionEndPanel(reason, ufo, score, bestScore, isNewBest);
    }

    /// <summary>Training earns nothing. Endurance counts as survived after 10 minutes.</summary>
    private void AwardCareerMerit(MissionEndReason reason, UFOManager ufo, int score, MedalTier medalTier)
    {
        lastMeritEarned = 0;
        lastCommendationMerit = 0;
        lastCommendations.Clear();
        lastMeritLost = 0;
        lastEnduranceSurvived = false;
        lastRankBefore = lastRankAfter = CommanderCareer.ActiveRank;
        lastMeritTotal = CommanderCareer.LoadMerit(commanderName);
        if (GameModes.IsTraining)
        {
            return;
        }

        lastEnduranceSurvived = GameModes.Active == GameMode.Endurance && missionElapsedSeconds >= CommanderCareer.EnduranceSurvivalSeconds;
        var survived = reason == MissionEndReason.Victory || lastEnduranceSurvived;
        // A shut-down earns no merit from the game itself (commendations still count) and costs a
        // rank-protected penalty. Endurance runs that held past the survival time are spared.
        var shutDown = lastOutcome.Tier == EndTier.ShutDown && !lastEnduranceSurvived;
        lastMeritEarned = shutDown ? 0 : CommanderCareer.MeritForGame(score, (int)medalTier, survived);

        var hazardSites = GetHazardSites();
        lastCommendations.AddRange(CommanderCareer.NewCommendations(commanderName, new CommanderCareer.GameStats
        {
            mode = GameModes.Active,
            difficulty = Difficulty.Active,
            victory = reason == MissionEndReason.Victory,
            medalTier = (int)medalTier,
            seconds = Mathf.FloorToInt(missionElapsedSeconds),
            contacts = ufo != null ? ufo.TotalContactsSpawned : 0,
            responded = ufo != null ? ufo.RespondedContactsCount : 0,
            missed = ufo != null ? ufo.ExpiredResponsesCount : 0,
            education = ufo != null ? ufo.Education : 0f,
            permitRisk = ufo != null ? ufo.PermitRisk : 0f,
            sitesContained = hazardSites != null ? hazardSites.SitesContained : 0,
            warheadsSeized = ufo != null ? ufo.WarheadsSeized : 0,
            wrecksRecovered = GetCrashSites() != null ? GetCrashSites().Recovered : 0,
        }));
        foreach (var c in lastCommendations)
        {
            lastCommendationMerit += c.Merit;
        }

        lastMeritEarned += lastCommendationMerit;
        if (shutDown)
        {
            // Penalty first, so it is measured against the rank held during the game.
            lastMeritLost = CommanderCareer.RemoveMeritRankProtected(commanderName, MissionOutcome.ShutDownMeritPenalty);
        }

        var result = CommanderCareer.AddMerit(commanderName, lastMeritEarned);
        lastRankBefore = result.before;
        lastRankAfter = result.after;
        lastMeritTotal = result.total;

        CommanderCareer.RecordGame(commanderName, new CommanderCareer.GameRecord
        {
            mode = GameModes.Active.ToString(),
            difficulty = Difficulty.Active.ToString(),
            minutes = GameModes.Active == GameMode.Mission ? Mathf.RoundToInt(missionDurationSeconds / 60f) : 0,
            rank = CommanderCareer.Label(result.before),
            promotedTo = result.after > result.before ? CommanderCareer.Label(result.after) : string.Empty,
            medal = medalTier == MedalTier.None ? string.Empty : medalTier.ToString(),
            score = score,
            seconds = Mathf.FloorToInt(missionElapsedSeconds),
            merit = lastMeritEarned - lastMeritLost,
            victory = reason == MissionEndReason.Victory,
            outcome = lastOutcome.Key,
            dateUtc = DateTime.UtcNow.ToString("o"),
            commendations = lastCommendations.ConvertAll(c => c.Id),
        });
    }

    /// <summary>Career lines for the mission end summary: merit, progress and any promotion.</summary>
    private string BuildCareerSummaryLines()
    {
        if (GameModes.IsTraining)
        {
            return "\n\n<color=#9FD3FF>Training earns no merit.</color>";
        }

        var fromCommendations = lastCommendationMerit > 0 ? $" ({lastCommendationMerit} from commendations)" : string.Empty;
        var meritPart = lastMeritLost > 0
            ? $"Merit -{lastMeritLost} (shut down, rank kept)" + (lastMeritEarned > 0 ? $", +{lastMeritEarned}{fromCommendations}" : string.Empty)
            : $"Merit +{lastMeritEarned}{fromCommendations}";
        var text = $"\n\n<color=#9FD3FF>{meritPart}  ·  {CommanderCareer.ProgressText(lastMeritTotal)}</color>";
        foreach (var c in lastCommendations)
        {
            text += $"\n<color=#FFDB73><b>COMMENDATION: {c.Title}</b></color>  <color=#9FD3FF>+{c.Merit} merit</color>";
        }

        if (lastRankAfter > lastRankBefore)
        {
            text += $"\n<color=#FFDB73><b>PROMOTED TO {CommanderCareer.Label(lastRankAfter).ToUpperInvariant()}</b></color>";
            for (var r = lastRankBefore + 1; r <= lastRankAfter; r++)
            {
                text += $"\n<color=#FFDB73>Unlocked: {CommanderCareer.UnlockText(r)}</color>";
            }

            text += "\n<color=#9AA3AD>(from your next game)</color>";
        }

        return text;
    }

    private void BuildMissionHud()
    {
        if (!enableMissionEndConditions || missionHudLabel != null)
        {
            return;
        }

        var canvasGo = new GameObject("MissionHudCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        missionHudPanel = new GameObject("MissionHudPanel", typeof(Image));
        missionHudPanel.transform.SetParent(canvasGo.transform, false);

        var panelImage = missionHudPanel.GetComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.58f);

        var panelRect = missionHudPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = new Vector2(20f, -20f);
        panelRect.sizeDelta = new Vector2(MissionHudWidth, MissionHudMinHeight);

        var labelGo = new GameObject("MissionHudLabel", typeof(Text));
        labelGo.transform.SetParent(missionHudPanel.transform, false);

        var labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(12f, 8f);
        labelRect.offsetMax = new Vector2(-12f, -8f);

        missionHudLabel = labelGo.GetComponent<Text>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        missionHudLabel.font = font;
        missionHudLabel.fontSize = 19;
        missionHudLabel.alignment = TextAnchor.UpperLeft;
        missionHudLabel.supportRichText = true;
        missionHudLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        missionHudLabel.verticalOverflow = VerticalWrapMode.Overflow;
        missionHudLabel.color = Color.white;
    }

    private void RefreshMissionHud()
    {
        if (!enableMissionEndConditions || missionHudLabel == null || missionEnded)
        {
            return;
        }

        var ufo = cachedUfoManager != null ? cachedUfoManager : GetComponent<UFOManager>();
        cachedUfoManager = ufo;

        var score = CalculateMissionScore(ufo);
        // Mission counts down; Endurance and Training count up.
        var totalSeconds = GameModes.HasTimeLimit
            ? Mathf.CeilToInt(Mathf.Max(0f, missionDurationSeconds - missionElapsedSeconds))
            : Mathf.FloorToInt(missionElapsedSeconds);
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;
        var timeLabel = GameModes.HasTimeLimit ? "Time Left" : "Time";
        var modeTitle = GameModes.Label(GameModes.Active).ToUpperInvariant();
        var medalTier = GetMedalTier(score);
        var nextMedalTarget = medalTier switch
        {
            MedalTier.None => ScaledMedalThreshold(bronzeScoreThreshold),
            MedalTier.Bronze => ScaledMedalThreshold(silverScoreThreshold),
            MedalTier.Silver => ScaledMedalThreshold(goldScoreThreshold),
            _ => -1,
        };

        if (ufo == null)
        {
            missionHudLabel.text =
                $"{modeTitle}\n" +
                $"{timeLabel}: {minutes}:{seconds:00}\n" +
                $"Score: {score}  Best: {bestScore}\n" +
                $"Priority: {currentPriority}\n" +
                BuildExpireStreakHudText(null);
            FitMissionHudPanelToText();
            return;
        }

        var pausedSuffix = GameMenuController.IsPaused ? "  [PAUSED]" : string.Empty;
        var opsSuffix = freeOpsMode ? "  [FREE OPS]" : string.Empty;
        var archangelSuffix = activeMissionMood == NarrativeMood.Mysterious ? "  [ARCHANGEL PROTOCOL]" : string.Empty;
        var difficultySuffix = $"  [{Difficulty.ActivePreset.Label.ToUpperInvariant()}]";
        var medalText = MedalTierToLabel(medalTier);
        var progressText = nextMedalTarget > 0
            ? $"Next Medal At: {nextMedalTarget}"
            : "Top Medal Reached";
        missionHudLabel.text =
            $"{modeTitle}{difficultySuffix}{pausedSuffix}{opsSuffix}{archangelSuffix}\n" +
            $"{timeLabel}: {minutes}:{seconds:00}  Score: {score}\n" +
            $"<color=#FFDB73>{RankedName}</color>\n" +
            (GameModes.IsTraining ? "<color=#9FD3FF>Training: no fail, no highscores. U = spawn contact, Shift+R = crash site, M = next rank (Shift+M reset)</color>\n" : string.Empty) +
            $"Best: {bestScore}  Medal: {medalText}\n" +
            $"Priority: {currentPriority}  {progressText}\n" +
            $"Contacts: {ufo.TotalContactsSpawned}  Responses: {ufo.RespondedContactsCount}  Missed: {ufo.ExpiredResponsesCount}\n" +
            $"Education: {Mathf.RoundToInt(ufo.Education)}  PermitRisk: {Mathf.RoundToInt(ufo.PermitRisk)}\n" +
            BuildExpireStreakHudText(ufo) +
            BuildSetbackHudText() +
            BuildHazardHudText();
        FitMissionHudPanelToText();
    }

    // The HUD gains lines as systems come online (squad, hazards, smuggling network),
    // so grow the backing panel to the text instead of letting it spill over the map.
    private void FitMissionHudPanelToText()
    {
        if (missionHudPanel == null || missionHudLabel == null)
        {
            return;
        }

        var panelRect = missionHudPanel.GetComponent<RectTransform>();
        const float verticalPadding = 16f; // matches label offsetMin.y (8) + offsetMax.y (8)
        var targetHeight = Mathf.Max(MissionHudMinHeight, missionHudLabel.preferredHeight + verticalPadding);
        if (!Mathf.Approximately(panelRect.sizeDelta.y, targetHeight))
        {
            panelRect.sizeDelta = new Vector2(panelRect.sizeDelta.x, targetHeight);
        }
    }

    private string BuildSetbackHudText()
    {
        var line = GetSetbacks()?.BuildHudLine();
        return string.IsNullOrEmpty(line) ? string.Empty : "\n" + line;
    }

    private SquadManager GetSquad()
    {
        return SquadManager.Instance != null ? SquadManager.Instance : GetComponent<SquadManager>();
    }

    private string BuildHazardHudText()
    {
        var squad = GetSquad();
        var squadLine = squad != null ? "\n" + squad.BuildHudLine() : string.Empty;
        return squadLine + BuildHazardAndNetworkHudText();
    }

    private string BuildHazardAndNetworkHudText()
    {
        var sites = GetHazardSites();
        var line = sites != null ? sites.BuildHudLine() : string.Empty;
        var network = GetSmugglingNetwork();
        var networkLine = network != null ? network.BuildHudLine() : string.Empty;

        var crash = GetCrashSites();
        var crashLine = crash != null ? crash.BuildHudLine() : string.Empty;

        var text = string.IsNullOrEmpty(line) ? string.Empty : "\n" + line;
        text = string.IsNullOrEmpty(crashLine) ? text : text + "\n" + crashLine;
        return string.IsNullOrEmpty(networkLine) ? text : text + "\n" + networkLine;
    }

    private SmugglingNetwork GetSmugglingNetwork()
    {
        return SmugglingNetwork.Instance != null ? SmugglingNetwork.Instance : GetComponent<SmugglingNetwork>();
    }

    private readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>> networkScoreLines = new();

    /// <summary>Network and warhead story score lines (label, points), refreshed on each call.</summary>
    private System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>> GetNetworkScoreLines()
    {
        networkScoreLines.Clear();
        var network = GetSmugglingNetwork();
        if (network != null)
        {
            network.AppendScoreLines(networkScoreLines);
        }

        GetCrashSites()?.AppendScoreLines(networkScoreLines);
        GetSetbacks()?.AppendScoreLines(networkScoreLines);
        return networkScoreLines;
    }

    private CrashSiteManager GetCrashSites()
    {
        return CrashSiteManager.Instance != null ? CrashSiteManager.Instance : GetComponent<CrashSiteManager>();
    }

    private HazardSiteManager GetHazardSites()
    {
        return HazardSiteManager.Instance != null ? HazardSiteManager.Instance : GetComponent<HazardSiteManager>();
    }

    private string BuildExpireStreakHudText(UFOManager ufo)
    {
        if (!enableConsecutiveExpireFail)
        {
            return "Miss Streak: OFF";
        }

        var streak = ufo != null ? ufo.ConsecutiveExpiredResponsesCount : 0;
        var threshold = Mathf.Max(1, consecutiveExpireFailThreshold);

        var color = "#A7E3FF";
        if (streak >= threshold - 1)
        {
            color = "#FF8A8A";
        }
        else if (streak >= Mathf.Max(1, threshold - 2))
        {
            color = "#FFD27A";
        }

        return $"Miss Streak: <color={color}>{streak}/{threshold}</color>";
    }

    private void PublishExpireStreakWarning(int streak, int threshold)
    {
        var queue = BoxMessageQueue.Instance != null
            ? BoxMessageQueue.Instance
            : UnityEngine.Object.FindAnyObjectByType<BoxMessageQueue>();
        if (queue == null)
        {
            return;
        }

        queue.Publish(new BoxMessage(
            triggerKey: ExpireStreakWarningTriggerKey,
            channel: BoxChannel.Info,
            severity: BoxSeverity.Critical,
            sourceTag: "Operations",
            title: "Command Warning",
            body: $"Response miss streak is {streak}/{threshold}.\nOne more missed response will fail the mission."));
    }

    /// <summary>Mule score lines for the mission end panel. Empty when no Mule cargo was seized, spilled or delivered.</summary>
    private string BuildMuleBreakdownLines(UFOManager ufo)
    {
        var hazardSites = GetHazardSites();
        var contained = hazardSites != null ? hazardSites.SitesContained : 0;
        var contaminated = hazardSites != null ? hazardSites.RegionsContaminated : 0;

        var networkLines = GetNetworkScoreLines();
        var squad = GetSquad();
        var exposures = squad != null ? squad.Exposures : 0;

        if (ufo == null || (ufo.WarheadsSeized == 0 && ufo.MuleCargoSpills == 0 && ufo.WarheadsDelivered == 0 && contained == 0 && contaminated == 0 && exposures == 0 && networkLines.Count == 0))
        {
            return string.Empty;
        }

        var parts = new System.Collections.Generic.List<string>(5 + networkLines.Count);
        foreach (var line in networkLines)
        {
            parts.Add(line.Value >= 0
                ? $"<color=#8CFF8C>+ {line.Key}: {line.Value}</color>"
                : $"<color=#FF9B9B>- {line.Key}: {-line.Value}</color>");
        }

        if (contained > 0)
        {
            parts.Add($"<color=#8CFF8C>+ Sites contained ({contained}): {contained * hazardSiteContainedBonusWeight}</color>");
        }

        if (contaminated > 0)
        {
            parts.Add($"<color=#FF9B9B>- Regions contaminated ({contaminated}): {contaminated * regionContaminatedPenaltyWeight}</color>");
        }

        if (ufo.WarheadsSeized > 0)
        {
            parts.Add($"<color=#8CFF8C>+ Warheads seized ({ufo.WarheadsSeized}): {ufo.WarheadsSeized * warheadSeizedBonusWeight}</color>");
        }

        if (ufo.MuleCargoSpills > 0)
        {
            parts.Add($"<color=#FF9B9B>- Cargo spills ({ufo.MuleCargoSpills}): {ufo.MuleCargoSpills * cargoSpillPenaltyWeight}</color>");
        }

        if (exposures > 0)
        {
            parts.Add($"<color=#FF9B9B>- Squad exposures ({exposures}): {exposures * squadExposurePenaltyWeight}</color>");
        }

        if (ufo.WarheadsDelivered > 0)
        {
            parts.Add($"<color=#FF9B9B>- Warheads delivered ({ufo.WarheadsDelivered}): {ufo.WarheadsDelivered * warheadDeliveredPenaltyWeight}</color>");
        }

        return "\n" + string.Join("\n", parts);
    }

    private static int ApplyDifficultyScoreMultiplier(int rawScore)
    {
        return Mathf.Max(0, Mathf.RoundToInt(rawScore * Difficulty.ActivePreset.ScoreMultiplier));
    }

    /// <summary>Score line for the mission end panel showing the difficulty multiplier. Empty on Normal.</summary>
    private static string BuildDifficultyBreakdownLine()
    {
        var preset = Difficulty.ActivePreset;
        if (Mathf.Approximately(preset.ScoreMultiplier, 1f))
        {
            return string.Empty;
        }

        var color = preset.ScoreMultiplier > 1f ? "#8CFF8C" : "#FF9B9B";
        return $"\n<color={color}>x Difficulty ({preset.Label}): {preset.ScoreMultiplier:0.0#}</color>";
    }

    private int CalculateMissionScore(UFOManager ufo)
    {
        if (ufo == null)
        {
            var fallbackTime = Mathf.RoundToInt(missionElapsedSeconds * fallbackTimeScoreMultiplier);
            return ApplyDifficultyScoreMultiplier(Mathf.Max(0, fallbackTime));
        }

        var baseScore = ufo.RespondedContactsCount * responseScoreWeight;
        var contactCoverage = ufo.TotalContactsSpawned * contactScoreWeight;
        var educationScore = Mathf.RoundToInt(ufo.Education * educationScoreWeight);
        var missPenalty = ufo.ExpiredResponsesCount * missedResponsePenaltyWeight;
        var riskPenalty = Mathf.RoundToInt(ufo.PermitRisk * permitRiskPenaltyWeight);
        var survivalBonus = Mathf.RoundToInt(Mathf.Min(missionElapsedSeconds, missionDurationSeconds));
        var warheadBonus = ufo.WarheadsSeized * warheadSeizedBonusWeight;
        var spillPenalty = ufo.MuleCargoSpills * cargoSpillPenaltyWeight;
        var deliveredPenalty = ufo.WarheadsDelivered * warheadDeliveredPenaltyWeight;
        var hazardSites = GetHazardSites();
        var containedBonus = hazardSites != null ? hazardSites.SitesContained * hazardSiteContainedBonusWeight : 0;
        var contaminationPenalty = hazardSites != null ? hazardSites.RegionsContaminated * regionContaminatedPenaltyWeight : 0;
        var squad = GetSquad();
        var exposurePenalty = squad != null ? squad.Exposures * squadExposurePenaltyWeight : 0;

        var networkPoints = 0;
        foreach (var line in GetNetworkScoreLines())
        {
            networkPoints += line.Value;
        }

        var rawScore = Mathf.Max(0, baseScore + contactCoverage + educationScore + survivalBonus + warheadBonus + containedBonus + networkPoints
                                    - missPenalty - riskPenalty - spillPenalty - deliveredPenalty - contaminationPenalty - exposurePenalty);
        return ApplyDifficultyScoreMultiplier(rawScore);
    }

    /// <summary>Longer missions need proportionally higher scores for each medal.</summary>
    private static int ScaledMedalThreshold(int threshold) => Mathf.RoundToInt(threshold * MissionLength.MedalScale);

    private MedalTier GetMedalTier(int score)
    {
        if (score >= ScaledMedalThreshold(goldScoreThreshold))
        {
            return MedalTier.Gold;
        }

        if (score >= ScaledMedalThreshold(silverScoreThreshold))
        {
            return MedalTier.Silver;
        }

        if (score >= ScaledMedalThreshold(bronzeScoreThreshold))
        {
            return MedalTier.Bronze;
        }

        return MedalTier.None;
    }

    private static string MedalTierToLabel(MedalTier tier)
    {
        return tier switch
        {
            MedalTier.Gold => "Gold",
            MedalTier.Silver => "Silver",
            MedalTier.Bronze => "Bronze",
            _ => "No Medal",
        };
    }

    private static Color GetMedalColor(MedalTier tier)
    {
        return tier switch
        {
            MedalTier.Gold => new Color(1f, 0.84f, 0.24f, 1f),
            MedalTier.Silver => new Color(0.85f, 0.88f, 0.92f, 1f),
            MedalTier.Bronze => new Color(0.83f, 0.56f, 0.34f, 1f),
            _ => new Color(0.75f, 0.75f, 0.75f, 1f),
        };
    }

    private void ShowMissionEndPanel(MissionEndReason reason, UFOManager ufo, int score, int bestScore, bool isNewBest)
    {
        if (missionEndPanel != null)
        {
            var existingCanvas = missionEndPanel.transform.parent != null
                ? missionEndPanel.transform.parent.gameObject
                : missionEndPanel;
            Destroy(existingCanvas);
            missionEndPanel = null;
        }

        // The message box would otherwise show through and around the end panel.
        SetBoxCanvasVisible(false);

        var canvasGo = new GameObject("MissionEndCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 2000;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        missionEndPanel = new GameObject("MissionEndPanel", typeof(Image));
        missionEndPanel.transform.SetParent(canvasGo.transform, false);

        var panelImage = missionEndPanel.GetComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.86f);

        var panelRect = missionEndPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        // Stacked top to bottom: heading, medal, summary, buttons. Each label gets a rect sized
        // to its own content; the 220-tall default rect let centred text drift onto its neighbours.
        const float endPanelWidth = 640f;
        const float endPanelHeight = 700f;
        panelRect.sizeDelta = new Vector2(endPanelWidth, endPanelHeight);

        var headingText = reason == MissionEndReason.Victory
            ? $"Mission Complete, {RankedName}"
            : GameModes.Active == GameMode.Endurance
                ? $"Endurance Over, {RankedName}"
                : lastOutcome.Tier == EndTier.ShutDown
                    ? $"X-Con Shut Down, {RankedName}"
                    : $"Mission Failed, {RankedName}";
        var heading = CreatePanelLabel(missionEndPanel.transform, "Heading", headingText, 34, new Vector2(0f, -22f));
        heading.alignment = TextAnchor.MiddleCenter;
        heading.rectTransform.sizeDelta = new Vector2(endPanelWidth - 40f, 48f);

        var medalTier = GetMedalTier(score);
        var badgeText = medalTier == MedalTier.None ? MedalTierToLabel(medalTier) : $"{MedalTierToLabel(medalTier)} Medal";
        var badge = CreatePanelLabel(missionEndPanel.transform, "MedalBadge", badgeText, 24, new Vector2(0f, -74f));
        badge.alignment = TextAnchor.MiddleCenter;
        badge.rectTransform.sizeDelta = new Vector2(endPanelWidth - 40f, 34f);
        badge.color = GetMedalColor(medalTier);

        var summary = BuildMissionSummary(reason, ufo, score, bestScore, isNewBest);
        const float summaryTop = 120f;
        const float buttonHeight = 46f;
        const float buttonBottomMargin = 24f;
        const float buttonTop = endPanelHeight - buttonBottomMargin - buttonHeight;
        var summaryLabel = CreatePanelLabel(missionEndPanel.transform, "Summary", summary, 18, new Vector2(0f, -summaryTop));
        summaryLabel.alignment = TextAnchor.UpperCenter;
        // Mule and difficulty lines make the summary length vary; shrink to fit above the buttons.
        summaryLabel.verticalOverflow = VerticalWrapMode.Truncate;
        summaryLabel.resizeTextForBestFit = true;
        summaryLabel.resizeTextMinSize = 12;
        summaryLabel.resizeTextMaxSize = 18;
        var summaryRect = summaryLabel.rectTransform;
        summaryRect.sizeDelta = new Vector2(endPanelWidth - 60f, buttonTop - summaryTop - 16f);

        var primaryButtonText = reason == MissionEndReason.Victory ? "Play Again" : "Retry";
        var secondaryButtonText = reason == MissionEndReason.Victory ? "Continue Ops" : "Review";

        var retryButton = CreatePanelButton(missionEndPanel.transform, "PrimaryActionButton", primaryButtonText, new Vector2(-105f, -buttonTop), new Vector2(190f, buttonHeight));
        retryButton.onClick.AddListener(RestartMission);

        var secondaryButton = CreatePanelButton(missionEndPanel.transform, "SecondaryActionButton", secondaryButtonText, new Vector2(105f, -buttonTop), new Vector2(190f, buttonHeight));
        if (reason == MissionEndReason.Victory)
        {
            secondaryButton.onClick.AddListener(EnterFreeOpsMode);
        }
        else
        {
            secondaryButton.onClick.AddListener(ReviewAfterFailure);
        }
    }

    private string BuildMissionSummary(MissionEndReason reason, UFOManager ufo, int score, int bestScore, bool isNewBest)
    {
        var elapsed = Mathf.Max(0, Mathf.FloorToInt(missionElapsedSeconds));
        var elapsedMinutes = elapsed / 60;
        var elapsedSecondsPart = elapsed % 60;

        var resultLine = lastOutcome.Story(lastMeritLost, lastEnduranceSurvived);
        if (GameModes.Active == GameMode.Endurance)
        {
            resultLine = $"You held the line for {elapsedMinutes}:{elapsedSecondsPart:00}.\n" + resultLine;
        }
        resultLine += BuildSetbackSummaryLine();
        var medalTier = GetMedalTier(score);
        var medalText = MedalTierToLabel(medalTier);

        if (ufo == null)
        {
            return $"{resultLine}\n\nTime: {elapsedMinutes}:{elapsedSecondsPart:00}\nScore: {score}\nMedal: {medalText}\nBest: {bestScore}{BuildCareerSummaryLines()}";
        }

        var responsePoints = ufo.RespondedContactsCount * responseScoreWeight;
        var coveragePoints = ufo.TotalContactsSpawned * contactScoreWeight;
        var educationPoints = Mathf.RoundToInt(ufo.Education * educationScoreWeight);
        var missedPenalty = ufo.ExpiredResponsesCount * missedResponsePenaltyWeight;
        var riskPenalty = Mathf.RoundToInt(ufo.PermitRisk * permitRiskPenaltyWeight);
        var survivalBonus = Mathf.RoundToInt(Mathf.Min(missionElapsedSeconds, missionDurationSeconds));

        var bestSuffix = isNewBest ? " (NEW)" : string.Empty;
        if (lastHighscorePlace > 0)
        {
            bestSuffix += $"\n<color=#FFDB73>Highscore list: #{lastHighscorePlace} on {Difficulty.ActivePreset.Label}</color>";
        }

        var muleLines = BuildMuleBreakdownLines(ufo);
        return $"{resultLine}\n\nMode: {GameModes.Label(GameModes.Active)}  Difficulty: {Difficulty.ActivePreset.Label}  Time: {elapsedMinutes}:{elapsedSecondsPart:00}\nContacts: {ufo.TotalContactsSpawned}  Responses: {ufo.RespondedContactsCount}  Missed: {ufo.ExpiredResponsesCount}\nEducation: {Mathf.RoundToInt(ufo.Education)}  PermitRisk: {Mathf.RoundToInt(ufo.PermitRisk)}\n\nScore Breakdown:\n<color=#8CFF8C>+ Responses: {responsePoints}</color>  <color=#8CFF8C>+ Coverage: {coveragePoints}</color>\n<color=#8CFF8C>+ Education: {educationPoints}</color>  <color=#8CFF8C>+ Survival: {survivalBonus}</color>\n<color=#FF9B9B>- Missed: {missedPenalty}</color>  <color=#FF9B9B>- Risk: {riskPenalty}</color>{muleLines}{BuildDifficultyBreakdownLine()}\n\nScore: {score}\nMedal: {medalText}\nBest: {bestScore}{bestSuffix}{BuildCareerSummaryLines()}";
    }

    /// <summary>Setback timeline and peak cartel power for the end screen; empty when neither applies.</summary>
    private MissionOutcome ClassifyOutcome(MissionEndReason reason, UFOManager ufo)
    {
        var breakKind = reason switch
        {
            MissionEndReason.PermitRiskFailure => BreakKind.Political,
            MissionEndReason.CriminalDominance => BreakKind.Criminal,
            MissionEndReason.ConsecutiveExpireFailure => BreakKind.Tempo,
            _ => BreakKind.None,
        };
        var setbacks = GetSetbacks();
        var network = GetSmugglingNetwork();
        return MissionOutcome.Classify(
            breakKind,
            setbacks != null ? setbacks.TakenCount : 0,
            setbacks != null ? setbacks.Count(SetbackKind.Political) : 0,
            ufo != null ? ufo.PermitRisk : 0f,
            permitRiskFailThreshold,
            network != null ? network.CartelPower : 0f,
            network != null && network.Stage >= 3);
    }

    private string BuildSetbackSummaryLine()
    {
        var text = string.Empty;
        var timeline = GetSetbacks()?.BuildTimeline();
        if (!string.IsNullOrEmpty(timeline))
        {
            text += $"\n<color=#FFB366>Setbacks: {timeline}</color>";
        }

        var network = GetSmugglingNetwork();
        if (network != null && network.CartelPeak >= 1f)
        {
            text += $"\n<color=#9AA3AD>Cartel power peaked at {Mathf.RoundToInt(network.CartelPeak)}.</color>";
        }

        return text;
    }

    private static Text CreatePanelLabel(Transform parent, string name, string content, int fontSize, Vector2 anchoredPosition)
    {
        var go = new GameObject(name, typeof(Text));
        go.transform.SetParent(parent, false);

        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = new Vector2(500f, 220f);

        var text = go.GetComponent<Text>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = TextAnchor.UpperCenter;
        text.color = Color.white;
        text.supportRichText = true;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = content;
        return text;
    }

    private static Button CreatePanelButton(Transform parent, string name, string label, Vector2 anchoredPosition, Vector2 size)
    {
        var go = new GameObject(name, typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        var image = go.GetComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0.92f);

        var button = go.GetComponent<Button>();

        var labelGo = new GameObject("Label", typeof(Text));
        labelGo.transform.SetParent(go.transform, false);

        var labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;

        var text = labelGo.GetComponent<Text>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.font = font;
        text.fontSize = 24;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.12f, 0.12f, 0.12f, 1f);
        text.text = label;

        return button;
    }

    private void RestartMission()
    {
        freeOpsMode = false;
        GameMenuController.SetPaused(false);
        SetBoxCanvasVisible(true);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private void EnterFreeOpsMode()
    {
        freeOpsMode = true;
        missionEnded = false;

        if (missionEndPanel != null)
        {
            var canvas = missionEndPanel.transform.parent != null
                ? missionEndPanel.transform.parent.gameObject
                : missionEndPanel;
            Destroy(canvas);
            missionEndPanel = null;
        }

        if (missionHudPanel != null)
        {
            missionHudPanel.SetActive(true);
        }

        SetBoxCanvasVisible(true);
        GameMenuController.SetPaused(false);
    }

    private void ReviewAfterFailure()
    {
        EnterFreeOpsMode();
    }

    private static void QuitMission()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
