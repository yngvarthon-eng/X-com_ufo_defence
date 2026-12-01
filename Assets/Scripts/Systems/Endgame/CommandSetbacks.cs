using System;
using System.Collections.Generic;
using UnityEngine;
using XCon.Smuggling;
using XCon.UI;

namespace XCon.Endgame
{
    /// <summary>The three meters that can break a run.</summary>
    public enum SetbackKind
    {
        Political = 0, // Permit risk reached its limit.
        Criminal = 1,  // Cartel power reached 100.
        Tempo = 2,     // Too many missed responses in a row.
    }

    /// <summary>All tuning numbers for setbacks (reprieves).</summary>
    public static class SetbackRules
    {
        /// <summary>Reprieves per run. Hard has none: the first break ends the run.</summary>
        public static int AllowedFor(DifficultyLevel level) => level switch
        {
            DifficultyLevel.Easy => 2,
            DifficultyLevel.Hard => 0,
            _ => 1,
        };

        public const int ScorePenalty = 500;

        // Oversight hearing (political).
        public const float PermitRiskAfterHearing = 50f;
        public const float OversightPermitGainMultiplier = 1.25f; // Per hearing, for the rest of the run.

        // Cartels take a region (criminal).
        public const float CartelPowerAfterTakeover = 50f;
        public const float TakeoverMuleShareMultiplier = 1.6f; // Per takeover: more smugglers fly Mules.

        // Command shake-up (tempo).
        public const float ShakeUpResponseWindowMultiplier = 0.9f; // Per shake-up: 10% less time to answer.

        public static string Title(SetbackKind kind) => kind switch
        {
            SetbackKind.Political => "Oversight Hearing",
            SetbackKind.Criminal => "Cartels Take a Region",
            _ => "Command Shake-up",
        };
    }

    /// <summary>
    /// Reprieves. The first time a meter breaks (permit risk, cartel power or the miss streak),
    /// the run goes on after a story event and a lasting penalty, as long as the difficulty allows
    /// another setback. When none are left, the break ends the run.
    /// </summary>
    public sealed class CommandSetbacks : MonoBehaviour
    {
        [Serializable]
        public struct SetbackRecord
        {
            public string kind;  // SetbackKind name.
            public int seconds;  // Mission time when it happened.
        }

        [Serializable]
        private sealed class SetbackState
        {
            public List<SetbackRecord> taken = new();
        }

        public static CommandSetbacks Instance { get; private set; }

        private SetbackState state = new();
        private UFOManager ufo;

        public int Allowed => SetbackRules.AllowedFor(Difficulty.Active);
        public int TakenCount => state.taken.Count;
        public int Remaining => Mathf.Max(0, Allowed - TakenCount);
        public IReadOnlyList<SetbackRecord> Taken => state.taken;

        // Lasting effects, read by UFOManager. 1 when there is no instance (e.g. before the scene is up).
        public static float PermitGainMultiplier => Instance == null ? 1f : Mathf.Pow(SetbackRules.OversightPermitGainMultiplier, Instance.Count(SetbackKind.Political));
        public static float MuleShareMultiplier => Instance == null ? 1f : Mathf.Pow(SetbackRules.TakeoverMuleShareMultiplier, Instance.Count(SetbackKind.Criminal));
        public static float ResponseWindowMultiplier => Instance == null ? 1f : Mathf.Pow(SetbackRules.ShakeUpResponseWindowMultiplier, Instance.Count(SetbackKind.Tempo));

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

        public int Count(SetbackKind kind)
        {
            var name = kind.ToString();
            var n = 0;
            foreach (var record in state.taken)
            {
                if (record.kind == name)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>
        /// Called when a meter breaks. Returns true if a reprieve absorbed it (the run goes on),
        /// false if none are left and the run should end.
        /// </summary>
        public bool TryAbsorb(SetbackKind kind, float missionSeconds)
        {
            if (Remaining <= 0)
            {
                return false;
            }

            state.taken.Add(new SetbackRecord { kind = kind.ToString(), seconds = Mathf.FloorToInt(missionSeconds) });
            var left = Remaining;
            var leftText = left switch
            {
                0 => "<b>That was your last reprieve.</b> If anything breaks again, the run is over.",
                1 => "You have <b>1</b> reprieve left.",
                _ => $"You have <b>{left}</b> reprieves left.",
            };

            string body;
            switch (kind)
            {
                case SetbackKind.Political:
                    ufo?.LowerPermitRiskTo(SetbackRules.PermitRiskAfterHearing);
                    body =
                        "Permit risk hit the limit and the oversight committee called X-Con in.\n" +
                        "After a long closed hearing, the permit survives, under conditions.\n\n" +
                        $"Permit risk is back to {SetbackRules.PermitRiskAfterHearing:0}, but X-Con is under oversight: " +
                        $"permit risk now rises {Mathf.RoundToInt((SetbackRules.OversightPermitGainMultiplier - 1f) * 100f)}% faster for the rest of the run. " +
                        $"Score -{SetbackRules.ScorePenalty}.";
                    break;

                case SetbackKind.Criminal:
                    SmugglingNetwork.Instance?.SetCartelPowerAfterTakeover(SetbackRules.CartelPowerAfterTakeover);
                    body =
                        "Cartel power hit 100. A coastal region now answers to the cartels: police are bought, " +
                        "ports are theirs, and X-Con teams are unwelcome there.\n\n" +
                        $"The cartels consolidate (power back to {SetbackRules.CartelPowerAfterTakeover:0}), " +
                        "but with a safe harbour they fly more Mules for the rest of the run. " +
                        $"Score -{SetbackRules.ScorePenalty}.";
                    break;

                default:
                    ufo?.ResetExpireStreak();
                    body =
                        "Too many contacts went unanswered. Command has been shaken up: the duty officers are replaced " +
                        "and the new staff take over mid-shift.\n\n" +
                        "The miss streak is cleared, but the new team is slower to brief: " +
                        $"you have {Mathf.RoundToInt((1f - SetbackRules.ShakeUpResponseWindowMultiplier) * 100f)}% less time to answer for the rest of the run. " +
                        $"Score -{SetbackRules.ScorePenalty}.";
                    break;
            }

            Debug.Log($"[Setbacks] {kind} absorbed at {missionSeconds:0}s. Remaining={left}.");
            StoryDecisionPanel.Show(
                "Command",
                $"Setback: {SetbackRules.Title(kind)}",
                body + "\n\n" + leftText,
                new StoryOption("Carry on", "Back to the operations room.", () => { }));
            return true;
        }

        /// <summary>HUD line, e.g. "Reprieves: 1/1". Empty in Training.</summary>
        public string BuildHudLine()
        {
            if (GameModes.IsTraining)
            {
                return string.Empty;
            }

            if (Allowed == 0)
            {
                return "<color=#FF9B9B>Reprieves: none (Hard)</color>";
            }

            var text = $"Reprieves: {Remaining}/{Allowed}";
            return Remaining == 0 ? $"<color=#FF9B9B>{text}</color>" : text;
        }

        /// <summary>One line per setback for the end screen, e.g. "Oversight Hearing at 12:10".</summary>
        public string BuildTimeline()
        {
            if (state.taken.Count == 0)
            {
                return string.Empty;
            }

            var parts = new List<string>(state.taken.Count);
            foreach (var record in state.taken)
            {
                var title = Enum.TryParse(record.kind, out SetbackKind kind) ? SetbackRules.Title(kind) : record.kind;
                parts.Add($"{title} at {record.seconds / 60}:{record.seconds % 60:00}");
            }

            return string.Join(", ", parts);
        }

        public void AppendScoreLines(List<KeyValuePair<string, int>> lines)
        {
            if (state.taken.Count > 0)
            {
                lines.Add(new KeyValuePair<string, int>($"Setbacks ({state.taken.Count})", -state.taken.Count * SetbackRules.ScorePenalty));
            }
        }

        public string ExportStateJson() => JsonUtility.ToJson(state);

        public void ImportStateJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            var loaded = JsonUtility.FromJson<SetbackState>(json);
            if (loaded != null)
            {
                state = loaded;
                state.taken ??= new List<SetbackRecord>();
            }
        }
    }
}
