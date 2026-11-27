using System;
using System.Collections.Generic;
using UnityEngine;

public enum CommanderRank
{
    Recruit = 0,
    Corporal = 1,
    Sergeant = 2,
    Lieutenant = 3,
    Captain = 4,
    Major = 5,
    Colonel = 6,
    General = 7,
}

/// <summary>
/// Career rank per commander name, kept in PlayerPrefs (browser storage on the web).
/// Every finished Mission or Endurance game earns merit; merit sets the rank, and each rank
/// adds one small, permanent bonus. The rank in effect for a game is fixed when the game
/// starts, so a promotion at mission end applies from the next game.
/// </summary>
public static class CommanderCareer
{
    private const string PrefKeyPrefix = "xcon.career.merit.";

    private static readonly int[] MeritForRank = { 0, 300, 900, 1800, 3200, 5000, 7500, 11000 };

    // Merit from one game: score / 10, plus medal and survival bonuses.
    public const int ScoreDivisor = 10;
    public const int BronzeBonus = 50;
    public const int SilverBonus = 100;
    public const int GoldBonus = 200;
    public const int SurvivalBonus = 50;
    /// <summary>Endurance always ends in failure; holding this long counts as surviving.</summary>
    public const float EnduranceSurvivalSeconds = 10f * 60f;

    /// <summary>Rank whose bonuses apply in the current game.</summary>
    public static CommanderRank ActiveRank { get; private set; } = CommanderRank.Recruit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveRank = CommanderRank.Recruit;
        ViewedCommander = "Commander";
    }

    /// <summary>Commander whose service record the About window shows: the name typed on the welcome screen, or the one playing.</summary>
    public static string ViewedCommander { get; set; } = "Commander";

    // ---- Storage ----

    public static int LoadMerit(string commanderName) => Mathf.Max(0, PlayerPrefs.GetInt(PrefKey(commanderName), 0));

    /// <summary>Add merit to a commander's career. Returns the rank before and after.</summary>
    public static (CommanderRank before, CommanderRank after, int total) AddMerit(string commanderName, int merit)
    {
        var oldTotal = LoadMerit(commanderName);
        var newTotal = oldTotal + Mathf.Max(0, merit);
        PlayerPrefs.SetInt(PrefKey(commanderName), newTotal);
        AddToRoster(commanderName);
        PlayerPrefs.Save();
        return (RankFor(oldTotal), RankFor(newTotal), newTotal);
    }

    /// <summary>Overwrite a career's merit. Used by the Training test key (M / Shift+M).</summary>
    public static void SetMerit(string commanderName, int merit)
    {
        PlayerPrefs.SetInt(PrefKey(commanderName), Mathf.Max(0, merit));
        AddToRoster(commanderName);
        PlayerPrefs.Save();
    }

    /// <summary>Fix the rank for the game about to be played.</summary>
    public static void SetActiveFromCommander(string commanderName)
    {
        ActiveRank = RankFor(LoadMerit(commanderName));
        ViewedCommander = DisplayName(commanderName);
    }

    private static string PrefKey(string commanderName) => PrefKeyPrefix + NameKey(commanderName);

    private static string NameKey(string commanderName) =>
        string.IsNullOrWhiteSpace(commanderName) ? "commander" : commanderName.Trim().ToLowerInvariant();

    private static string DisplayName(string commanderName) =>
        string.IsNullOrWhiteSpace(commanderName) ? "Commander" : commanderName.Trim();

    // ---- Service record ----

    private const string RecordPrefKeyPrefix = "xcon.career.record.";
    private const string RosterPrefKey = "xcon.career.roster";
    public const int RecentGamesKept = 10;

    /// <summary>One finished Mission or Endurance game.</summary>
    [Serializable]
    public struct GameRecord
    {
        public string mode;        // GameMode name.
        public string difficulty;  // DifficultyLevel name.
        public string rank;        // Rank held during the game.
        public string promotedTo;  // Rank reached at the end, or "" if no promotion.
        public string medal;       // "Gold", "Silver", "Bronze" or "".
        public int score;
        public int seconds;
        public int merit;
        public bool victory;
        public string dateUtc;     // ISO 8601.
    }

    /// <summary>Lifetime totals for one commander, plus the latest games (newest first).</summary>
    [Serializable]
    public class ServiceRecord
    {
        public int missionGames;
        public int missionWins;
        public int enduranceGames;
        public int bestMissionScore;
        public int bestEnduranceSeconds;
        public int gold;
        public int silver;
        public int bronze;
        public int promotions;
        public int totalSeconds;
        public string firstGameUtc = string.Empty;
        public List<GameRecord> recent = new();

        public int GamesPlayed => missionGames + enduranceGames;
    }

    [Serializable]
    private class Roster
    {
        public List<string> names = new();
    }

    public static ServiceRecord LoadRecord(string commanderName)
    {
        var json = PlayerPrefs.GetString(RecordPrefKeyPrefix + NameKey(commanderName), string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new ServiceRecord();
        }

        try
        {
            var record = JsonUtility.FromJson<ServiceRecord>(json) ?? new ServiceRecord();
            record.recent ??= new List<GameRecord>();
            return record;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Career] Could not read the service record, starting fresh: {e.Message}");
            return new ServiceRecord();
        }
    }

    /// <summary>Add a finished game to the commander's service record.</summary>
    public static void RecordGame(string commanderName, GameRecord game)
    {
        var record = LoadRecord(commanderName);
        if (game.mode == nameof(GameMode.Endurance))
        {
            record.enduranceGames++;
            record.bestEnduranceSeconds = Mathf.Max(record.bestEnduranceSeconds, game.seconds);
        }
        else
        {
            record.missionGames++;
            record.missionWins += game.victory ? 1 : 0;
            record.bestMissionScore = Mathf.Max(record.bestMissionScore, game.score);
        }

        switch (game.medal)
        {
            case "Gold": record.gold++; break;
            case "Silver": record.silver++; break;
            case "Bronze": record.bronze++; break;
        }

        record.promotions += string.IsNullOrEmpty(game.promotedTo) ? 0 : 1;
        record.totalSeconds += Mathf.Max(0, game.seconds);
        if (string.IsNullOrEmpty(record.firstGameUtc))
        {
            record.firstGameUtc = game.dateUtc;
        }

        record.recent.Insert(0, game);
        if (record.recent.Count > RecentGamesKept)
        {
            record.recent.RemoveRange(RecentGamesKept, record.recent.Count - RecentGamesKept);
        }

        PlayerPrefs.SetString(RecordPrefKeyPrefix + NameKey(commanderName), JsonUtility.ToJson(record));
        AddToRoster(commanderName);
        PlayerPrefs.Save();
    }

    /// <summary>Every commander name with a career on this device, in the order first seen.</summary>
    public static List<string> LoadRoster()
    {
        var json = PlayerPrefs.GetString(RosterPrefKey, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new List<string>();
        }

        try
        {
            return JsonUtility.FromJson<Roster>(json)?.names ?? new List<string>();
        }
        catch (Exception)
        {
            return new List<string>();
        }
    }

    private static void AddToRoster(string commanderName)
    {
        var roster = LoadRoster();
        var key = NameKey(commanderName);
        if (roster.Exists(n => NameKey(n) == key))
        {
            return;
        }

        roster.Add(DisplayName(commanderName));
        PlayerPrefs.SetString(RosterPrefKey, JsonUtility.ToJson(new Roster { names = roster }));
    }

    // ---- Ranks ----

    public static CommanderRank RankFor(int merit)
    {
        var rank = CommanderRank.Recruit;
        for (var i = 0; i < MeritForRank.Length; i++)
        {
            if (merit >= MeritForRank[i])
            {
                rank = (CommanderRank)i;
            }
        }

        return rank;
    }

    public static int MeritNeeded(CommanderRank rank) => MeritForRank[(int)rank];

    public static bool IsTopRank(CommanderRank rank) => rank == CommanderRank.General;

    public static CommanderRank Next(CommanderRank rank) => IsTopRank(rank) ? rank : rank + 1;

    public static string Label(CommanderRank rank) => rank.ToString();

    public static string ShortLabel(CommanderRank rank) => rank switch
    {
        CommanderRank.Recruit => "Rct.",
        CommanderRank.Corporal => "Cpl.",
        CommanderRank.Sergeant => "Sgt.",
        CommanderRank.Lieutenant => "Lt.",
        CommanderRank.Captain => "Capt.",
        CommanderRank.Major => "Maj.",
        CommanderRank.Colonel => "Col.",
        _ => "Gen.",
    };

    /// <summary>What reaching this rank unlocks. Empty for Recruit.</summary>
    public static string UnlockText(CommanderRank rank) => rank switch
    {
        CommanderRank.Corporal => "5% longer answer window",
        CommanderRank.Sergeant => $"squad refit (L) takes {RefitSecondsAtSergeant:0} s instead of {RefitSecondsBase:0} s",
        CommanderRank.Lieutenant => "Analysis reports name a Mule's hazard class without Tracking",
        CommanderRank.Captain => $"start each game with +{CaptainStartEducation:0} Education",
        CommanderRank.Major => "the hazmat team works 25% faster",
        CommanderRank.Colonel => "once per game, a missed contact gets a second chance",
        CommanderRank.General => "the General's insignia, and the Archangel briefings speak to you as an equal",
        _ => string.Empty,
    };

    /// <summary>"420 / 900 to Lieutenant", or "11,200 merit, top rank".</summary>
    public static string ProgressText(int merit)
    {
        var rank = RankFor(merit);
        if (IsTopRank(rank))
        {
            return $"{merit:N0} merit, top rank";
        }

        var next = Next(rank);
        return $"{merit:N0} / {MeritNeeded(next):N0} to {Label(next)}";
    }

    // ---- Merit for one game ----

    public static int MeritForGame(int score, int medalTier, bool survived)
    {
        var medalBonus = medalTier switch
        {
            1 => BronzeBonus,
            2 => SilverBonus,
            3 => GoldBonus,
            _ => 0,
        };

        return Mathf.Max(0, score) / ScoreDivisor + medalBonus + (survived ? SurvivalBonus : 0);
    }

    // ---- Bonuses for the active rank ----

    private static bool AtLeast(CommanderRank rank) => ActiveRank >= rank;

    public const float RefitSecondsBase = 20f;
    public const float RefitSecondsAtSergeant = 12f;
    public const float CaptainStartEducation = 5f;

    public static float ResponseWindowMultiplier => AtLeast(CommanderRank.Corporal) ? 1.05f : 1f;
    public static float RefitSeconds => AtLeast(CommanderRank.Sergeant) ? RefitSecondsAtSergeant : RefitSecondsBase;
    public static bool KnowsMuleHazard => AtLeast(CommanderRank.Lieutenant);
    public static float StartEducationBonus => AtLeast(CommanderRank.Captain) ? CaptainStartEducation : 0f;
    public static float HazmatTimeMultiplier => AtLeast(CommanderRank.Major) ? 0.75f : 1f;
    public static bool HasSecondChance => AtLeast(CommanderRank.Colonel);
    public static bool IsGeneral => AtLeast(CommanderRank.General);
}
