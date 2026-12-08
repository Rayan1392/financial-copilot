using System.Collections.Concurrent;

namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>
/// Feature 194 FR-7: free questions per user and Tehran day, and one global daily budget (a governor on cost). Held in
/// process memory like Feature 186's counter: a restart resets them, which is acceptable for a free helper on one API
/// instance. A failed model call gives its unit back.
/// </summary>
public interface IHelpAssistantAllowance
{
    HelpAllowanceTicket? TryTake(string userKey, int dailyLimitPerUser, int globalDailyLimit, out string? limit);
    void Refund(HelpAllowanceTicket ticket);
    int Remaining(string userKey, int dailyLimitPerUser);
    int GlobalUsedToday();
}

public sealed record HelpAllowanceTicket(string UserKey, DateOnly Day);

public sealed class InMemoryHelpAssistantAllowance(TimeProvider? timeProvider = null) : IHelpAssistantAllowance
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, int> users = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private DateOnly day;
    private int global;

    public HelpAllowanceTicket? TryTake(string userKey, int dailyLimitPerUser, int globalDailyLimit, out string? limit)
    {
        lock (gate)
        {
            var today = Roll();
            var used = users.GetValueOrDefault(userKey);
            if (used >= dailyLimitPerUser)
            {
                limit = HelpOutcomes.DailyLimit;
                return null;
            }

            if (global >= globalDailyLimit)
            {
                limit = HelpOutcomes.GlobalLimit;
                return null;
            }

            users[userKey] = used + 1;
            global++;
            limit = null;
            return new HelpAllowanceTicket(userKey, today);
        }
    }

    public void Refund(HelpAllowanceTicket ticket)
    {
        lock (gate)
        {
            if (Roll() != ticket.Day)
                return;
            if (users.TryGetValue(ticket.UserKey, out var used) && used > 0)
                users[ticket.UserKey] = used - 1;
            if (global > 0)
                global--;
        }
    }

    public int Remaining(string userKey, int dailyLimitPerUser)
    {
        lock (gate)
        {
            Roll();
            return Math.Max(0, dailyLimitPerUser - users.GetValueOrDefault(userKey));
        }
    }

    public int GlobalUsedToday()
    {
        lock (gate)
        {
            Roll();
            return global;
        }
    }

    private DateOnly Roll()
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().ToOffset(TehranOffset).DateTime);
        if (today != day)
        {
            users.Clear();
            global = 0;
            day = today;
        }

        return today;
    }
}

/// <summary>
/// Feature 194 FR-8: after <see cref="FailureThreshold"/> failures of the primary model in a row the primary is skipped
/// for <see cref="OpenFor"/>; one success closes it again.
/// </summary>
public sealed class HelpAssistantBreaker(TimeProvider? timeProvider = null)
{
    public const int FailureThreshold = 5;
    public static readonly TimeSpan OpenFor = TimeSpan.FromSeconds(60);

    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly object gate = new();
    private int failures;
    private DateTimeOffset openUntil = DateTimeOffset.MinValue;

    public bool IsOpen
    {
        get
        {
            lock (gate)
                return time.GetUtcNow() < openUntil;
        }
    }

    public string State => IsOpen ? "open" : "closed";

    public void Success()
    {
        lock (gate)
        {
            failures = 0;
            openUntil = DateTimeOffset.MinValue;
        }
    }

    public void Failure()
    {
        lock (gate)
        {
            failures++;
            if (failures >= FailureThreshold)
            {
                openUntil = time.GetUtcNow() + OpenFor;
                failures = 0;
            }
        }
    }
}
