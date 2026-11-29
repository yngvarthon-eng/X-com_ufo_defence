using System;
using UnityEngine;

public enum MissionLengthOption
{
    Standard = 0, // The difficulty's own length: Easy 20, Normal / Hard 15 minutes.
    Min30 = 1,
    Min45 = 2,
    Min60 = 3,
}

/// <summary>
/// How long a Mission-mode game lasts. Works like <see cref="Difficulty"/>: <see cref="Selected"/> is the
/// player's choice (persisted) and <see cref="Active"/> is locked when a mission starts.
/// Long missions get a slow ramp after the standard length, so the late game keeps pushing,
/// and medal thresholds grow with the length so medals stay comparable.
/// </summary>
public static class MissionLength
{
    private const string SelectedPrefKey = "xcon.missionLength.selected";

    // Ramp for long missions, counted from the end of the standard length.
    private const float LongSpawnGainPerMinute = 0.02f;    // +2% contacts per minute past standard...
    private const float LongMaxSpawnMultiplier = 1.8f;     // ...up to 1.8x.
    private const float LongTimeoutLossPerMinute = 0.006f; // -0.6% response time per minute...
    private const float LongMinTimeoutMultiplier = 0.8f;   // ...down to 80%.

    public static MissionLengthOption Active { get; private set; } = MissionLengthOption.Standard;

    public static MissionLengthOption Selected
    {
        get
        {
            var raw = PlayerPrefs.GetInt(SelectedPrefKey, (int)MissionLengthOption.Standard);
            return Enum.IsDefined(typeof(MissionLengthOption), raw) ? (MissionLengthOption)raw : MissionLengthOption.Standard;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Active = MissionLengthOption.Standard;
    }

    public static void SetSelected(MissionLengthOption option)
    {
        PlayerPrefs.SetInt(SelectedPrefKey, (int)option);
        PlayerPrefs.Save();
    }

    /// <summary>Make the selected length the active one. Call only when a mission starts.</summary>
    public static void LockForMission() => Active = Selected;

    public static MissionLengthOption Next(MissionLengthOption option) =>
        (MissionLengthOption)(((int)option + 1) % Enum.GetValues(typeof(MissionLengthOption)).Length);

    /// <summary>Length in seconds for a difficulty. Standard uses the difficulty preset.</summary>
    public static float SecondsFor(MissionLengthOption option, DifficultyLevel level) => option switch
    {
        MissionLengthOption.Min30 => 30f * 60f,
        MissionLengthOption.Min45 => 45f * 60f,
        MissionLengthOption.Min60 => 60f * 60f,
        _ => Difficulty.For(level).MissionDurationSeconds,
    };

    public static float ActiveSeconds => SecondsFor(Active, Difficulty.Active);

    public static int MinutesFor(MissionLengthOption option, DifficultyLevel level) =>
        Mathf.RoundToInt(SecondsFor(option, level) / 60f);

    public static string Label(MissionLengthOption option, DifficultyLevel level) =>
        option == MissionLengthOption.Standard
            ? $"Standard ({MinutesFor(option, level)} min)"
            : $"{MinutesFor(option, level)} min";

    /// <summary>Short tag for lists, e.g. "30 min". Empty for Standard, so old entries read as before.</summary>
    public static string Tag(MissionLengthOption option) => option switch
    {
        MissionLengthOption.Min30 => "30 min",
        MissionLengthOption.Min45 => "45 min",
        MissionLengthOption.Min60 => "60 min",
        _ => string.Empty,
    };

    /// <summary>Medal thresholds scale with the length in Mission mode. Endurance and Training use 1.</summary>
    public static float MedalScale =>
        GameModes.Active != GameMode.Mission
            ? 1f
            : Mathf.Max(1f, ActiveSeconds / Difficulty.ActivePreset.MissionDurationSeconds);

    private static float MinutesPastStandard(float elapsedSeconds)
    {
        if (GameModes.Active != GameMode.Mission || Active == MissionLengthOption.Standard)
        {
            return 0f;
        }

        return Mathf.Max(0f, elapsedSeconds - Difficulty.ActivePreset.MissionDurationSeconds) / 60f;
    }

    public static float SpawnMultiplier(float elapsedSeconds) =>
        Mathf.Min(LongMaxSpawnMultiplier, 1f + LongSpawnGainPerMinute * MinutesPastStandard(elapsedSeconds));

    public static float TimeoutMultiplier(float elapsedSeconds) =>
        Mathf.Max(LongMinTimeoutMultiplier, 1f - LongTimeoutLossPerMinute * MinutesPastStandard(elapsedSeconds));

    /// <summary>Highscore / best-score key suffix. Standard keeps the original keys.</summary>
    public static string KeySuffix(MissionLengthOption option) =>
        option == MissionLengthOption.Standard ? string.Empty : $".len{(int)option}";

    public static bool TryParse(string value, out MissionLengthOption option)
    {
        option = MissionLengthOption.Standard;
        return !string.IsNullOrWhiteSpace(value)
               && Enum.TryParse(value, ignoreCase: true, out option)
               && Enum.IsDefined(typeof(MissionLengthOption), option);
    }
}
