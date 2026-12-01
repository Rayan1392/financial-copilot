namespace FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

public enum MonthlyActivityAlertScope
{
    /// <summary>«نمادهای دنبال‌شده‌ی من».</summary>
    FollowedSymbols,

    /// <summary>«همه‌ی شرکت‌ها».</summary>
    AllCompanies
}

public enum MonthlyActivityAlertMode
{
    /// <summary>«جهش‌ها و افت‌های بزرگ»: only reports that reach <see cref="MonthlyActivitySignalLevel.Big"/>.</summary>
    BigMoves,

    /// <summary>«همه‌ی تغییرات مهم»: every report with a signal.</summary>
    AllImportantChanges
}

public static class MonthlyActivityAlertModeRules
{
    public static bool Covers(this MonthlyActivityAlertMode mode, MonthlyActivitySignalLevel highestLevel) =>
        mode switch
        {
            MonthlyActivityAlertMode.BigMoves => highestLevel == MonthlyActivitySignalLevel.Big,
            MonthlyActivityAlertMode.AllImportantChanges => highestLevel >= MonthlyActivitySignalLevel.Important,
            _ => false
        };
}

/// <summary>
/// Credits for one message (owner decision, 2026-12-01): fewer than 10 followed companies 1; 10 to 20, both ends
/// included, 2; more than 20 or all companies 5.
/// </summary>
public static class AlertPriceTierPolicy
{
    public const int SmallListCredits = 1;
    public const int MediumListCredits = 2;
    public const int WideCredits = 5;

    public static int CreditsPerMessage(MonthlyActivityAlertScope scope, int followedCompanies)
    {
        if (followedCompanies < 0) throw new ArgumentOutOfRangeException(nameof(followedCompanies));
        if (scope == MonthlyActivityAlertScope.AllCompanies) return WideCredits;
        return followedCompanies switch
        {
            < 10 => SmallListCredits,
            <= 20 => MediumListCredits,
            _ => WideCredits
        };
    }
}

/// <summary>Whether a correction of an already announced report is worth a second message (OQ-258).</summary>
public static class CorrectionPolicy
{
    public static bool ShouldNotifyAgain(
        IReadOnlyCollection<MonthlyActivitySignal> announced,
        IReadOnlyCollection<MonthlyActivitySignal> corrected)
    {
        ArgumentNullException.ThrowIfNull(announced);
        ArgumentNullException.ThrowIfNull(corrected);
        if (corrected.Count == 0) return false;

        var announcedLevel = announced.Count == 0 ? MonthlyActivitySignalLevel.None : announced.Max(signal => signal.Level);
        if (corrected.Max(signal => signal.Level) > announcedLevel) return true;

        return corrected.Any(now => now.Direction != MonthlyActivitySignalDirection.None && announced.Any(before =>
            before.Kind == now.Kind
            && before.Product == now.Product
            && before.Direction != MonthlyActivitySignalDirection.None
            && before.Direction != now.Direction));
    }
}

public enum AlertSpendingDecision
{
    Allowed,
    CapReached
}

/// <summary>One user's choice for monthly production and sales alerts. One per actor.</summary>
public sealed class MonthlyActivityAlertSubscription
{
    public const int MinimumMonthlyCap = 1;
    public const int MaximumMonthlyCap = 5000;
    public const int DefaultFollowedSymbolsCap = 30;
    public const int DefaultAllCompaniesCap = 150;

    private MonthlyActivityAlertSubscription(
        Guid tenantId,
        Guid actorId,
        string actorType,
        bool enabled,
        MonthlyActivityAlertScope scope,
        MonthlyActivityAlertMode mode,
        int monthlyCreditCap,
        ReportMonth? capNoticeMonth,
        bool noCreditNoticeSent,
        int version)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        if (actorId == Guid.Empty) throw new ArgumentException("Actor id is required.", nameof(actorId));
        if (string.IsNullOrWhiteSpace(actorType)) throw new ArgumentException("Actor type is required.", nameof(actorType));
        EnsureCap(monthlyCreditCap);

        TenantId = tenantId;
        ActorId = actorId;
        ActorType = actorType.Trim();
        Enabled = enabled;
        Scope = scope;
        Mode = mode;
        MonthlyCreditCap = monthlyCreditCap;
        CapNoticeMonth = capNoticeMonth;
        NoCreditNoticeSent = noCreditNoticeSent;
        Version = version;
    }

    public Guid TenantId { get; }

    public Guid ActorId { get; }

    public string ActorType { get; }

    public bool Enabled { get; private set; }

    public MonthlyActivityAlertScope Scope { get; private set; }

    public MonthlyActivityAlertMode Mode { get; private set; }

    public int MonthlyCreditCap { get; private set; }

    /// <summary>The spending month for which the "cap reached" notice was already sent.</summary>
    public ReportMonth? CapNoticeMonth { get; private set; }

    /// <summary>True from the "credits finished" notice until a later message is charged.</summary>
    public bool NoCreditNoticeSent { get; private set; }

    public int Version { get; private set; }

    /// <summary>The state of a user who never saved a choice: off, followed symbols, big moves.</summary>
    public static MonthlyActivityAlertSubscription NotSet(Guid tenantId, Guid actorId, string actorType) =>
        new(tenantId, actorId, actorType, false, MonthlyActivityAlertScope.FollowedSymbols,
            MonthlyActivityAlertMode.BigMoves, DefaultFollowedSymbolsCap, null, false, 0);

    public static MonthlyActivityAlertSubscription Restore(
        Guid tenantId,
        Guid actorId,
        string actorType,
        bool enabled,
        MonthlyActivityAlertScope scope,
        MonthlyActivityAlertMode mode,
        int monthlyCreditCap,
        ReportMonth? capNoticeMonth,
        bool noCreditNoticeSent,
        int version) =>
        new(tenantId, actorId, actorType, enabled, scope, mode, monthlyCreditCap, capNoticeMonth, noCreditNoticeSent, version);

    public static int DefaultCap(MonthlyActivityAlertScope scope) =>
        scope == MonthlyActivityAlertScope.AllCompanies ? DefaultAllCompaniesCap : DefaultFollowedSymbolsCap;

    /// <summary>Saves the user's choice. A missing cap means the default of the chosen scope.</summary>
    public void Change(bool enabled, MonthlyActivityAlertScope scope, MonthlyActivityAlertMode mode, int? monthlyCreditCap)
    {
        if (!Enum.IsDefined(scope)) throw new ArgumentOutOfRangeException(nameof(scope));
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var cap = monthlyCreditCap ?? DefaultCap(scope);
        EnsureCap(cap);

        // A higher cap reopens the month, so the notice may be sent again when the new cap is reached.
        if (cap > MonthlyCreditCap) CapNoticeMonth = null;
        Enabled = enabled;
        Scope = scope;
        Mode = mode;
        MonthlyCreditCap = cap;
        Version++;
    }

    /// <summary>Credits already spent or held in <paramref name="spentThisMonth"/> plus the price must fit the cap.</summary>
    public AlertSpendingDecision DecideSpending(int spentThisMonth, int price)
    {
        if (spentThisMonth < 0) throw new ArgumentOutOfRangeException(nameof(spentThisMonth));
        if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price));
        return spentThisMonth + price <= MonthlyCreditCap ? AlertSpendingDecision.Allowed : AlertSpendingDecision.CapReached;
    }

    /// <summary>Returns true the first time the cap is reached in a spending month; the notice is sent once.</summary>
    public bool TryMarkCapNotice(ReportMonth spendingMonth)
    {
        if (CapNoticeMonth == spendingMonth) return false;
        CapNoticeMonth = spendingMonth;
        Version++;
        return true;
    }

    /// <summary>Returns true when the "credits finished" notice has not been sent since the last charge.</summary>
    public bool TryMarkNoCreditNotice()
    {
        if (NoCreditNoticeSent) return false;
        NoCreditNoticeSent = true;
        Version++;
        return true;
    }

    public void RecordCharge()
    {
        if (!NoCreditNoticeSent) return;
        NoCreditNoticeSent = false;
        Version++;
    }

    private static void EnsureCap(int cap)
    {
        if (cap is < MinimumMonthlyCap or > MaximumMonthlyCap)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cap), $"Monthly credit cap must be {MinimumMonthlyCap} to {MaximumMonthlyCap}.");
        }
    }
}
