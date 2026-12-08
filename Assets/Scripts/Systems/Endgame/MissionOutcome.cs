using UnityEngine;

namespace XCon.Endgame
{
    /// <summary>How a run ended, from best to worst.</summary>
    public enum EndTier
    {
        Win = 0,       // The clock ran out with X-Con still standing.
        CarriesOn = 1, // Mission failed, but X-Con carries on: no survival merit.
        ShutDown = 2,  // X-Con is shut down: merit penalty (rank protected).
    }

    /// <summary>Flavour of a win, picked in priority order by <see cref="MissionOutcome.Classify"/>.</summary>
    public enum WinVariant
    {
        None = 0,          // Not a win, or a plain win.
        NetworkBroken = 1, // The broker was exposed: the smuggling ring is broken.
        Comeback = 2,      // Won after at least one setback.
        Shadow = 3,        // Won, but cartel power is high.
        Narrow = 4,        // Won, but permit risk is close to the limit.
        Clean = 5,         // No setbacks, low permit risk, low cartel power.
    }

    /// <summary>Why a run broke. Mirrors the meters that can end it.</summary>
    public enum BreakKind
    {
        None = 0,      // Victory.
        Political = 1, // Permit risk.
        Criminal = 2,  // Cartel power.
        Tempo = 3,     // Miss streak.
    }

    /// <summary>Everything the end screen, service record and highscores need to describe one ending.</summary>
    public readonly struct MissionOutcome
    {
        // Win variant thresholds (fractions of the permit risk limit; cartel power 0-100).
        public const float NarrowPermitFraction = 0.75f;
        public const float ShadowCartelPower = 60f;
        public const float CleanPermitFraction = 0.4f;
        public const float CleanCartelPower = 25f;

        /// <summary>Merit lost when X-Con is shut down. Never takes a commander below the start of their rank.</summary>
        public const int ShutDownMeritPenalty = 150;

        public readonly EndTier Tier;
        public readonly WinVariant Variant;
        public readonly BreakKind Break;

        public MissionOutcome(EndTier tier, WinVariant variant, BreakKind breakKind)
        {
            Tier = tier;
            Variant = variant;
            Break = breakKind;
        }

        /// <summary>
        /// Political collapse always shuts X-Con down. Criminal dominance and command collapse leave
        /// X-Con standing, unless an Oversight Hearing already happened this run: then the committee
        /// has run out of patience and any failure shuts X-Con down.
        /// </summary>
        public static MissionOutcome Classify(
            BreakKind breakKind,
            int setbacksTaken,
            int hearingsTaken,
            float permitRisk,
            float permitRiskLimit,
            float cartelPower,
            bool brokerExposed)
        {
            if (breakKind == BreakKind.None)
            {
                var permitFraction = permitRiskLimit > 0f ? permitRisk / permitRiskLimit : 0f;
                WinVariant variant;
                if (brokerExposed)
                {
                    variant = WinVariant.NetworkBroken;
                }
                else if (setbacksTaken > 0)
                {
                    variant = WinVariant.Comeback;
                }
                else if (cartelPower >= ShadowCartelPower)
                {
                    variant = WinVariant.Shadow;
                }
                else if (permitFraction >= NarrowPermitFraction)
                {
                    variant = WinVariant.Narrow;
                }
                else if (permitFraction < CleanPermitFraction && cartelPower < CleanCartelPower)
                {
                    variant = WinVariant.Clean;
                }
                else
                {
                    variant = WinVariant.None;
                }

                return new MissionOutcome(EndTier.Win, variant, BreakKind.None);
            }

            var tier = breakKind == BreakKind.Political || hearingsTaken > 0 ? EndTier.ShutDown : EndTier.CarriesOn;
            return new MissionOutcome(tier, WinVariant.None, breakKind);
        }

        /// <summary>Short name for lists: "Network Broken", "X-Con Carries On", "Shut Down"...</summary>
        public string Label => Tier switch
        {
            EndTier.Win => Variant switch
            {
                WinVariant.NetworkBroken => "Network Broken",
                WinVariant.Comeback => "Comeback",
                WinVariant.Shadow => "Shadow Win",
                WinVariant.Narrow => "Narrow Win",
                WinVariant.Clean => "Clean Sweep",
                _ => "Won",
            },
            EndTier.CarriesOn => "X-Con Carries On",
            _ => "Shut Down",
        };

        /// <summary>Rich-text colour for the label.</summary>
        public string Color => Tier switch
        {
            EndTier.Win => Variant == WinVariant.Shadow || Variant == WinVariant.Narrow ? "#E8D48A" : "#8CFF8C",
            EndTier.CarriesOn => "#FFB870",
            _ => "#FF9B9B",
        };

        public string ColoredLabel => $"<color={Color}>{Label}</color>";

        /// <summary>Stored in records and highscores; parsed back by <see cref="LabelFromKey"/>.</summary>
        public string Key => Tier == EndTier.Win ? $"Win.{Variant}" : Tier.ToString();

        /// <summary>Coloured label for a stored key. Empty for old records without one.</summary>
        public static string ColoredLabelFromKey(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            if (key.StartsWith("Win."))
            {
                return System.Enum.TryParse(key.Substring(4), out WinVariant v)
                    ? new MissionOutcome(EndTier.Win, v, BreakKind.None).ColoredLabel
                    : string.Empty;
            }

            return System.Enum.TryParse(key, out EndTier t)
                ? new MissionOutcome(t, WinVariant.None, BreakKind.None).ColoredLabel
                : string.Empty;
        }

        /// <summary>Two or three sentences for the end screen, below the heading.</summary>
        /// <param name="meritLost">Merit actually taken by a shut-down (after rank protection).</param>
        /// <param name="enduranceSurvived">Endurance run that held past the survival time: keeps survival merit, no shut-down penalty.</param>
        public string Story(int meritLost, bool enduranceSurvived)
        {
            switch (Tier)
            {
                case EndTier.Win:
                    return Variant switch
                    {
                        WinVariant.NetworkBroken =>
                            "<b>Network Broken.</b> NIA exposed the broker and the Mule pipeline is falling apart. The coast is quieter than it has been in years.",
                        WinVariant.Comeback =>
                            "<b>Comeback.</b> X-Con was knocked down and got back up. The setbacks are on file, but so is the result.",
                        WinVariant.Shadow =>
                            "<b>Shadow Win.</b> The skies held, but the cartels grew rich while you watched them. Someone will have to deal with them next.",
                        WinVariant.Narrow =>
                            "<b>Narrow Win.</b> You held the line, but the oversight committee is one bad day from pulling the permit.",
                        WinVariant.Clean =>
                            "<b>Clean Sweep.</b> Low permit risk, the cartels kept small, no setbacks. A textbook operation.",
                        _ => "You held the line until the mission timer elapsed.",
                    };

                case EndTier.CarriesOn:
                    var what = Break == BreakKind.Criminal
                        ? "The cartels took control of the coast and X-Con has lost the region."
                        : "Command tempo collapsed from repeated missed responses.";
                    var merit = enduranceSurvived
                        ? "you held long enough to keep the survival merit."
                        : "the programme survives, but this run earns no survival merit.";
                    return $"{what}\n<b>Mission failed, X-Con carries on:</b> {merit}";

                default:
                    var cause = Break switch
                    {
                        BreakKind.Political => "Permit risk exceeded acceptable limits and the oversight committee pulled the permit.",
                        BreakKind.Criminal => "The cartels took the coast. After the earlier oversight hearing, the committee had no patience left.",
                        _ => "Command tempo collapsed. After the earlier oversight hearing, the committee had no patience left.",
                    };
                    var penalty = meritLost > 0
                        ? $"Merit -{meritLost}, but you keep your rank."
                        : enduranceSurvived
                            ? "You held out long enough: no merit penalty."
                            : "Your rank protects your merit: no penalty.";
                    return $"{cause}\n<b>X-Con has been shut down.</b> {penalty}";
            }
        }

        public static BreakKind ToBreak(SetbackKind kind) => kind switch
        {
            SetbackKind.Political => BreakKind.Political,
            SetbackKind.Criminal => BreakKind.Criminal,
            _ => BreakKind.Tempo,
        };

        /// <summary>Clamp a merit loss so the commander stays at or above the start of their current rank.</summary>
        public static int ProtectedLoss(int meritTotal, int rankFloor, int wantedLoss) =>
            Mathf.Clamp(meritTotal - rankFloor, 0, Mathf.Max(0, wantedLoss));
    }
}
