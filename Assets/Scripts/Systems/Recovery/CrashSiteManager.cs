using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XCon.UI.Boxes;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace XCon.Recovery
{
    /// <summary>Pure numbers for crash sites (the "Tech Race" in GameDesignDocument.md).</summary>
    public static class CrashSiteRules
    {
        /// <summary>Chance that an intercepted alien craft comes down in one piece, per segment name.</summary>
        public static float CrashChance(string segment) => segment switch
        {
            "Dark" => 0.6f,   // Low-tech Gen 0 hulls: they fall rather than vanish.
            "Green" => 0.45f,
            "Grey" => 0.35f,  // Greys tend to self-destruct or get pulled out.
            _ => 0f,
        };

        /// <summary>Seconds until the salvagers reach a site (Normal), scaled by the difficulty's answer window.</summary>
        public const float SalvagerArrivalSecondsNormal = 60f;

        /// <summary>The recovery team's travel time. Once it arrives, the site is secured.</summary>
        public const float TeamTravelSeconds = 12f;

        /// <summary>Time on site to lift the wreck once secured.</summary>
        public const float RecoverySeconds = 25f;

        public const float RecoveredEducationGain = 3f;

        /// <summary>Permit risk when salvagers sell a wreck on (before the difficulty multiplier).</summary>
        public const float LostPermitRisk = 6f;

        public const int RecoveredScore = 200;
        public const int LostScorePenalty = 100;

        public static float SalvagerArrivalSeconds => SalvagerArrivalSecondsNormal * Difficulty.ActivePreset.ResponseTimeoutMultiplier;

        public static readonly Color MarkerColor = new(0.45f, 0.85f, 1f, 1f);
        public static readonly Color UrgentColor = new(1f, 0.35f, 0.3f, 1f);
        public static readonly Color SecuredColor = new(0.55f, 1f, 0.55f, 1f);
    }

    [Serializable]
    public sealed class CrashSiteSave
    {
        public int id;
        public int contactId;
        public string craft;
        public float remainingSeconds;
        public float x;
        public float y;
    }

    [Serializable]
    public sealed class CrashSitesSave
    {
        public int nextSiteId = 1;
        public int recovered;
        public int lost;
        public int teamTargetId; // 0 = team at base.
        public float teamTravelRemaining;
        public float teamWorkRemaining;
        public List<CrashSiteSave> sites = new();
    }

    /// <summary>
    /// Crash sites left by intercepted alien craft. Each site is a race: send the recovery team (key R)
    /// before the salvagers arrive. A recovered wreck gives Education and score; a lost one is sold on
    /// the black market and raises Permit Risk. One team, one site at a time.
    /// </summary>
    public sealed class CrashSiteManager : MonoBehaviour
    {
        private sealed class CrashSite
        {
            public int Id;
            public int ContactId;
            public string Craft;
            public float RemainingSeconds; // Until the salvagers arrive (gameplay time).
            public Vector2 ViewportPosition;
            public RectTransform Marker;
            public Image Ring;
            public Text Label;
        }

        public static CrashSiteManager Instance { get; private set; }

        private readonly List<CrashSite> openSites = new();
        private int nextSiteId = 1;

        private CrashSite teamTarget;
        private float teamTravelRemaining;
        private float teamWorkRemaining;

        private UFOManager ufo;
        private RectTransform markerLayer;

        public int Recovered { get; private set; }
        public int Lost { get; private set; }
        public int OpenSiteCount => openSites.Count;

        private bool TeamSecured => teamTarget != null && teamTravelRemaining <= 0f;

        private void Awake()
        {
            Instance = this;
            ufo = GetComponent<UFOManager>();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        // ---------------------------------------------------------------------
        // Sites
        // ---------------------------------------------------------------------

        /// <summary>Open a crash site where an intercepted craft came down. Position is in viewport space (0..1).</summary>
        public void CreateSite(int contactId, string craft, Vector2 viewportPosition)
        {
            var site = new CrashSite
            {
                Id = nextSiteId++,
                ContactId = contactId,
                Craft = string.IsNullOrWhiteSpace(craft) ? "Unknown craft" : craft,
                RemainingSeconds = CrashSiteRules.SalvagerArrivalSeconds,
            };
            CreateMarker(site, viewportPosition);
            openSites.Add(site);

            Publish(
                $"crash/site/{site.Id}",
                BoxSeverity.Critical,
                "Craft Down",
                $"Contact #{contactId} came down intact. Crash site #{site.Id}: {site.Craft}.\n" +
                $"Salvagers are on their way and will reach it in {FormatSeconds(site.RemainingSeconds)}.\n\n" +
                $"Press R to send the recovery team. It travels {CrashSiteRules.TeamTravelSeconds:0} s, secures the site " +
                $"and needs {CrashSiteRules.RecoverySeconds:0} s to lift the wreck. One site at a time." +
                (teamTarget != null ? $"\n\nThe team is busy at site #{teamTarget.Id}." : string.Empty));
        }

        private void Update()
        {
            if (GameMenuController.IsPaused)
            {
                return;
            }

            var dt = Time.unscaledDeltaTime;
            TickSalvagers(dt);
            TickTeam(dt);
            AnimateMarkers();

            if (WasRecoveryKeyPressed())
            {
                if (IsShiftHeld() && GameModes.IsTraining)
                {
                    // Training test: drop a crash site to practise the race.
                    CreateSite(contactId: 0, "Dark craft (training)", new Vector2(UnityEngine.Random.Range(0.25f, 0.75f), UnityEngine.Random.Range(0.3f, 0.7f)));
                }
                else
                {
                    DispatchTeam();
                }
            }
        }

        private void TickSalvagers(float dt)
        {
            for (var i = openSites.Count - 1; i >= 0; i--)
            {
                var site = openSites[i];
                if (site == teamTarget && TeamSecured)
                {
                    continue; // Our team holds the site.
                }

                site.RemainingSeconds -= dt;
                if (site.RemainingSeconds <= 0f)
                {
                    LoseSite(site);
                }
            }
        }

        private void TickTeam(float dt)
        {
            if (teamTarget == null)
            {
                return;
            }

            if (teamTravelRemaining > 0f)
            {
                teamTravelRemaining -= dt;
                if (teamTravelRemaining <= 0f)
                {
                    teamTravelRemaining = 0f;
                    Publish(
                        $"crash/secured/{teamTarget.Id}",
                        BoxSeverity.Info,
                        "Site Secured",
                        $"The recovery team holds crash site #{teamTarget.Id}. The salvagers turned back.\n" +
                        $"Lifting the wreck: {FormatSeconds(teamWorkRemaining)}.");
                }

                return;
            }

            teamWorkRemaining -= dt;
            if (teamWorkRemaining <= 0f)
            {
                var site = teamTarget;
                teamTarget = null;
                teamWorkRemaining = 0f;
                RecoverSite(site);
            }
        }

        private void RecoverSite(CrashSite site)
        {
            RemoveSite(site);
            Recovered++;
            ufo?.AddEducationFromHazard(CrashSiteRules.RecoveredEducationGain);

            Publish(
                $"crash/recovered/{site.Id}",
                BoxSeverity.Info,
                "Wreck Recovered",
                $"The {site.Craft.ToLowerInvariant()} from site #{site.Id} is on its way to the lab.\n" +
                $"Education +{CrashSiteRules.RecoveredEducationGain:0}. Recovered this game: {Recovered}." +
                WaitingLine());
        }

        private void LoseSite(CrashSite site)
        {
            if (site == teamTarget)
            {
                teamTarget = null;
                teamTravelRemaining = 0f;
                teamWorkRemaining = 0f;
            }

            RemoveSite(site);
            Lost++;
            ufo?.AddPermitRiskFromHazard(CrashSiteRules.LostPermitRisk);
            XCon.Smuggling.SmugglingNetwork.Instance?.AddCartelPower(XCon.Smuggling.NetworkRules.CartelLostWreckGain);

            Publish(
                $"crash/lost/{site.Id}",
                BoxSeverity.Warn,
                "Wreck Lost",
                $"Salvagers reached crash site #{site.Id} first. The {site.Craft.ToLowerInvariant()} will surface on the black market.\n" +
                "Permit risk and cartel power have risen." + WaitingLine());
        }

        private void RemoveSite(CrashSite site)
        {
            openSites.Remove(site);
            if (site.Marker != null)
            {
                Destroy(site.Marker.gameObject);
            }
        }

        private string WaitingLine()
        {
            var waiting = 0;
            foreach (var s in openSites)
            {
                if (s != teamTarget)
                {
                    waiting++;
                }
            }

            if (waiting == 0)
            {
                return string.Empty;
            }

            return teamTarget == null
                ? $"\n{waiting} crash site(s) still waiting. Press R to send the team."
                : $"\n{waiting} crash site(s) still waiting.";
        }

        /// <summary>The site the salvagers will reach first, not counting the one the team is on.</summary>
        private CrashSite MostUrgentSite()
        {
            CrashSite best = null;
            foreach (var site in openSites)
            {
                if (site != teamTarget && (best == null || site.RemainingSeconds < best.RemainingSeconds))
                {
                    best = site;
                }
            }

            return best;
        }

        private void DispatchTeam()
        {
            if (teamTarget != null)
            {
                Publish(
                    "crash/team/busy",
                    BoxSeverity.Info,
                    "Recovery Team Busy",
                    teamTravelRemaining > 0f
                        ? $"The team is on its way to site #{teamTarget.Id}, there in {FormatSeconds(teamTravelRemaining)}."
                        : $"The team is lifting the wreck at site #{teamTarget.Id}. Done in {FormatSeconds(teamWorkRemaining)}.");
                return;
            }

            var site = MostUrgentSite();
            if (site == null)
            {
                Publish("crash/team/idle", BoxSeverity.Info, "Recovery Team", "No crash sites. Intercepted alien craft sometimes come down in one piece.");
                return;
            }

            teamTarget = site;
            teamTravelRemaining = CrashSiteRules.TeamTravelSeconds;
            teamWorkRemaining = CrashSiteRules.RecoverySeconds;
            var race = site.RemainingSeconds <= teamTravelRemaining
                ? "\n<color=#FF9B9B>The salvagers will likely get there first.</color>"
                : string.Empty;
            Publish(
                $"crash/team/{site.Id}",
                BoxSeverity.Info,
                "Recovery Team Sent",
                $"The team is heading to crash site #{site.Id} ({site.Craft}), the most urgent one.\n" +
                $"There in {FormatSeconds(teamTravelRemaining)}; the salvagers are {FormatSeconds(site.RemainingSeconds)} out.{race}");
        }

        // ---------------------------------------------------------------------
        // Score, HUD, save
        // ---------------------------------------------------------------------

        /// <summary>Score lines (label, points) for the mission end panel and the score total.</summary>
        public void AppendScoreLines(List<KeyValuePair<string, int>> lines)
        {
            if (Recovered > 0)
            {
                lines.Add(new KeyValuePair<string, int>($"Wrecks recovered ({Recovered})", Recovered * CrashSiteRules.RecoveredScore));
            }

            if (Lost > 0)
            {
                lines.Add(new KeyValuePair<string, int>($"Wrecks lost ({Lost})", -Lost * CrashSiteRules.LostScorePenalty));
            }
        }

        /// <summary>One HUD line, or empty when there is nothing to show.</summary>
        public string BuildHudLine()
        {
            if (openSites.Count == 0 && teamTarget == null)
            {
                return string.Empty;
            }

            var urgent = MostUrgentSite();
            var sites = urgent != null
                ? $"{openSites.Count} open, salvagers {FormatSeconds(urgent.RemainingSeconds)}"
                : $"{openSites.Count} open";
            var team = teamTarget == null
                ? "ready [R]"
                : teamTravelRemaining > 0f
                    ? $"to #{teamTarget.Id} {FormatSeconds(teamTravelRemaining)}"
                    : $"lifting #{teamTarget.Id} {FormatSeconds(teamWorkRemaining)}";
            return $"Crash sites: {sites}  |  Recovery: {team}";
        }

        public string ExportStateJson()
        {
            var save = new CrashSitesSave
            {
                nextSiteId = nextSiteId,
                recovered = Recovered,
                lost = Lost,
                teamTargetId = teamTarget != null ? teamTarget.Id : 0,
                teamTravelRemaining = teamTravelRemaining,
                teamWorkRemaining = teamWorkRemaining,
            };

            foreach (var site in openSites)
            {
                save.sites.Add(new CrashSiteSave
                {
                    id = site.Id,
                    contactId = site.ContactId,
                    craft = site.Craft,
                    remainingSeconds = site.RemainingSeconds,
                    x = site.ViewportPosition.x,
                    y = site.ViewportPosition.y,
                });
            }

            return JsonUtility.ToJson(save);
        }

        /// <summary>Restore totals, open sites and the team from a save. Empty input (older saves) leaves a fresh state.</summary>
        public void ImportStateJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            CrashSitesSave save;
            try
            {
                save = JsonUtility.FromJson<CrashSitesSave>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Crash] Could not read saved crash sites: {e.Message}");
                return;
            }

            if (save == null)
            {
                return;
            }

            foreach (var site in openSites)
            {
                if (site.Marker != null)
                {
                    Destroy(site.Marker.gameObject);
                }
            }

            openSites.Clear();
            teamTarget = null;
            teamTravelRemaining = 0f;
            teamWorkRemaining = 0f;
            Recovered = Mathf.Max(0, save.recovered);
            Lost = Mathf.Max(0, save.lost);

            var maxId = 0;
            foreach (var saved in save.sites ?? new List<CrashSiteSave>())
            {
                if (saved == null)
                {
                    continue;
                }

                var site = new CrashSite
                {
                    Id = saved.id,
                    ContactId = saved.contactId,
                    Craft = string.IsNullOrWhiteSpace(saved.craft) ? "Unknown craft" : saved.craft,
                    RemainingSeconds = Mathf.Max(1f, saved.remainingSeconds),
                };
                CreateMarker(site, new Vector2(saved.x, saved.y));
                openSites.Add(site);
                maxId = Mathf.Max(maxId, site.Id);

                if (saved.id == save.teamTargetId)
                {
                    teamTarget = site;
                    teamTravelRemaining = Mathf.Max(0f, save.teamTravelRemaining);
                    teamWorkRemaining = Mathf.Max(0.1f, save.teamWorkRemaining);
                }
            }

            nextSiteId = Mathf.Max(save.nextSiteId, maxId + 1);

            if (openSites.Count > 0)
            {
                Publish(
                    "crash/restored",
                    BoxSeverity.Warn,
                    "Crash Sites Open",
                    $"{openSites.Count} crash site(s) are still open from the saved mission." +
                    (teamTarget != null ? $"\nThe recovery team is at site #{teamTarget.Id}." : "\nPress R to send the recovery team."));
            }
        }

        // ---------------------------------------------------------------------
        // Input and messages
        // ---------------------------------------------------------------------

        private static bool WasRecoveryKeyPressed()
        {
            if (GameMenuController.IsTypingInTextField || GameManager.IsWelcomeOpen)
            {
                return false;
            }

#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.R))
            {
                return true;
            }
#endif
            return false;
        }

        private static bool IsShiftHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed))
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
            {
                return true;
            }
#endif
            return false;
        }

        private static void Publish(string key, BoxSeverity severity, string title, string body)
        {
            var queue = BoxMessageQueue.Instance != null ? BoxMessageQueue.Instance : UnityEngine.Object.FindAnyObjectByType<BoxMessageQueue>();
            if (queue == null)
            {
                return;
            }

            queue.Publish(new BoxMessage(
                triggerKey: key,
                channel: BoxChannel.Info,
                severity: severity,
                sourceTag: "Recovery",
                title: title,
                body: body));
        }

        private static string FormatSeconds(float seconds)
        {
            var total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{total / 60}:{total % 60:00}";
        }

        // ---------------------------------------------------------------------
        // Markers: a ring with a countdown, on an overlay canvas like the hazard sites.
        // ---------------------------------------------------------------------

        private void EnsureMarkerLayer()
        {
            if (markerLayer != null)
            {
                return;
            }

            var canvasGo = new GameObject("CrashSiteCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1050; // Same layer as hazard sites: above the HUD, below the menu.

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            markerLayer = canvasGo.GetComponent<RectTransform>();
        }

        private void CreateMarker(CrashSite site, Vector2 viewportPosition)
        {
            EnsureMarkerLayer();

            var markerGo = new GameObject($"CrashSite_{site.Id}", typeof(RectTransform));
            markerGo.transform.SetParent(markerLayer, false);
            var rect = markerGo.GetComponent<RectTransform>();
            var clamped = new Vector2(Mathf.Clamp(viewportPosition.x, 0.08f, 0.92f), Mathf.Clamp(viewportPosition.y, 0.12f, 0.9f));
            site.ViewportPosition = clamped;
            rect.anchorMin = clamped;
            rect.anchorMax = clamped;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(56f, 56f);

            var ringGo = new GameObject("Ring", typeof(Image));
            ringGo.transform.SetParent(markerGo.transform, false);
            var ring = ringGo.GetComponent<Image>();
            ring.sprite = XCon.Smuggling.HazardSiteManager.GetRingSprite();
            ring.color = CrashSiteRules.MarkerColor;
            ring.raycastTarget = false;
            var ringRect = ring.rectTransform;
            ringRect.anchorMin = Vector2.zero;
            ringRect.anchorMax = Vector2.one;
            ringRect.offsetMin = Vector2.zero;
            ringRect.offsetMax = Vector2.zero;

            var labelGo = new GameObject("Label", typeof(Text));
            labelGo.transform.SetParent(markerGo.transform, false);
            var label = labelGo.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 14;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.UpperCenter;
            label.color = CrashSiteRules.MarkerColor;
            label.raycastTarget = false;
            var labelRect = label.rectTransform;
            labelRect.anchorMin = new Vector2(0.5f, 0f);
            labelRect.anchorMax = new Vector2(0.5f, 0f);
            labelRect.pivot = new Vector2(0.5f, 1f);
            labelRect.anchoredPosition = new Vector2(0f, -4f);
            labelRect.sizeDelta = new Vector2(170f, 20f);

            site.Marker = rect;
            site.Ring = ring;
            site.Label = label;
        }

        private void AnimateMarkers()
        {
            var t = Time.unscaledTime;
            foreach (var site in openSites)
            {
                if (site.Ring == null)
                {
                    continue;
                }

                var secured = site == teamTarget && TeamSecured;
                var urgent = !secured && site.RemainingSeconds <= 15f;
                var color = secured ? CrashSiteRules.SecuredColor : urgent ? CrashSiteRules.UrgentColor : CrashSiteRules.MarkerColor;
                var pulse = 0.5f + 0.5f * Mathf.Sin(t * (urgent ? 7f : 3f) + site.Id);
                var ringColor = color;
                ringColor.a = secured ? 0.95f : Mathf.Lerp(0.45f, 1f, pulse);
                site.Ring.color = ringColor;

                // The ring closes in as the salvagers get nearer.
                var scale = secured ? 0.8f : Mathf.Lerp(0.75f, 1.2f, Mathf.Clamp01(site.RemainingSeconds / CrashSiteRules.SalvagerArrivalSeconds));
                site.Marker.localScale = new Vector3(scale, scale, 1f);

                site.Label.color = color;
                site.Label.text = secured
                    ? $"#{site.Id} SECURED {FormatSeconds(teamWorkRemaining)}"
                    : site == teamTarget
                        ? $"#{site.Id} TEAM {FormatSeconds(teamTravelRemaining)} / {FormatSeconds(site.RemainingSeconds)}"
                        : $"#{site.Id} CRASH {FormatSeconds(site.RemainingSeconds)}";
            }
        }

        // ---------------------------------------------------------------------
        // Debug
        // ---------------------------------------------------------------------

        [ContextMenu("Debug/Incident: Crash Site")]
        private void DebugCrashSite()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[Crash] Enter Play Mode to run the debug action.");
                return;
            }

            CreateSite(contactId: 0, "Dark craft", new Vector2(UnityEngine.Random.Range(0.25f, 0.75f), UnityEngine.Random.Range(0.3f, 0.7f)));
        }
    }
}
