using System.Diagnostics;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Runs the API container's headless Chromium on a generated local page, for the Telegram pictures whose text
/// needs browser shaping (monthly trend) or whose drawing code is the web's own (Feature 191 statements).
/// One owner of the browser budget: at most two pages at once, a finite wait for a slot, a finite run time,
/// the whole process tree killed on timeout, and the temporary profile folder removed afterwards.
/// </summary>
internal static class HeadlessChromiumRunner
{
    internal sealed record Result(int ExitCode, string StandardOutput, string StandardError);

    internal static readonly TimeSpan SlotWait = TimeSpan.FromSeconds(20);
    internal static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(20);

    private static readonly SemaphoreSlim Slots = new(2);

    /// <summary>Runs <paramref name="work"/> with a browser slot and a fresh temporary folder.</summary>
    internal static T WithSlot<T>(string purpose, Func<DirectoryInfo, T> work)
    {
        if (!Slots.Wait(SlotWait))
            throw new TimeoutException($"{purpose} browser renderer is busy.");
        var directory = Directory.CreateTempSubdirectory("sapio-chromium-");
        try
        {
            return work(directory);
        }
        finally
        {
            try { directory.Delete(recursive: true); }
            catch (IOException) { /* A browser child may still be releasing its profile. */ }
            catch (UnauthorizedAccessException) { }
            Slots.Release();
        }
    }

    /// <summary>
    /// Starts Chromium on <paramref name="pageUri"/> with the shared safety flags and <paramref name="arguments"/>.
    /// Only generated local HTML is loaded; the pages set a CSP that disallows network access.
    /// </summary>
    internal static Result Run(DirectoryInfo directory, string purpose, Uri pageUri, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(FindBrowser())
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in new[] {
            "--headless", "--no-sandbox", "--disable-dev-shm-usage",
            "--disable-gpu", "--disable-background-networking", "--no-first-run",
            "--no-default-browser-check", "--disable-extensions",
            "--user-data-dir=" + Path.Combine(directory.FullName, "profile") }
            .Concat(arguments).Append(pageUri.AbsoluteUri))
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException($"Cannot start the {purpose} browser.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(RunTimeout))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException($"{purpose} browser rendering timed out.");
        }
        return new Result(process.ExitCode, stdout.GetAwaiter().GetResult(), errors.GetAwaiter().GetResult());
    }

    internal static bool IsPng(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 8 && bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71 &&
        bytes[4] == 13 && bytes[5] == 10 && bytes[6] == 26 && bytes[7] == 10;

    internal static string FindBrowser()
    {
        var configured = Environment.GetEnvironmentVariable("TELEGRAM_CHART_BROWSER");
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        if (OperatingSystem.IsLinux())
        {
            if (File.Exists("/usr/bin/chromium-headless-shell")) return "/usr/bin/chromium-headless-shell";
            return "/usr/bin/chromium";
        }
        foreach (var path in new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google/Chrome/Application/chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft/Edge/Application/msedge.exe") })
            if (File.Exists(path)) return path;
        throw new InvalidOperationException("Set TELEGRAM_CHART_BROWSER to an installed Chromium executable.");
    }
}
