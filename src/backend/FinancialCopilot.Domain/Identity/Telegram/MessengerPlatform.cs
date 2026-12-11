namespace FinancialCopilot.Domain.Identity.Telegram;

/// <summary>
/// Feature 202: the messenger a bot user, chat, link or update belongs to. Telegram and Bale user and chat ids are
/// separate number spaces, so every messenger identity is (platform, id), never the id alone.
/// </summary>
public enum MessengerPlatform
{
    Telegram = 1,
    Bale = 2
}

public static class MessengerPlatforms
{
    /// <summary>Value of the <c>Platform</c> column; existing rows are <c>Telegram</c>.</summary>
    public static string ToStorage(this MessengerPlatform platform) => platform switch
    {
        MessengerPlatform.Telegram => "Telegram",
        MessengerPlatform.Bale => "Bale",
        _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unknown messenger platform.")
    };

    /// <summary>Lower-case prefix of idempotency keys, external user ids and route segments (<c>telegram</c>, <c>bale</c>).</summary>
    public static string Key(this MessengerPlatform platform) => platform switch
    {
        MessengerPlatform.Telegram => "telegram",
        MessengerPlatform.Bale => "bale",
        _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unknown messenger platform.")
    };

    /// <summary>The messenger's Persian name for user-facing text.</summary>
    public static string PersianName(this MessengerPlatform platform) => platform switch
    {
        MessengerPlatform.Telegram => "تلگرام",
        MessengerPlatform.Bale => "بله",
        _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unknown messenger platform.")
    };

    /// <summary>Reads a storage value or key, case-insensitively; an empty value is Telegram (rows and callers before Feature 202).</summary>
    public static bool TryParse(string? value, out MessengerPlatform platform)
    {
        platform = MessengerPlatform.Telegram;
        if (string.IsNullOrWhiteSpace(value)) return true;
        switch (value.Trim().ToLowerInvariant())
        {
            case "telegram":
                return true;
            case "bale":
                platform = MessengerPlatform.Bale;
                return true;
            default:
                return false;
        }
    }
}
