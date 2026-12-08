using System.Diagnostics;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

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

    /// <summary>
    /// Feature 191 change «answer-card-images»: opens <paramref name="pageUri"/> and awaits the page's
    /// <paramref name="promiseExpression"/> (a string) over the DevTools protocol on a local port, in real time. Pages
    /// whose capture is asynchronous (decoding, canvas encoding) need this: under --virtual-time-budget the dump can
    /// come before the capture ends. Same safety flags, slot, time limit and process-tree kill as <see cref="Run"/>.
    /// </summary>
    internal static string Evaluate(DirectoryInfo directory, string purpose, Uri pageUri, IEnumerable<string> arguments,
        string promiseExpression)
    {
        var profile = Path.Combine(directory.FullName, "profile");
        var start = new ProcessStartInfo(FindBrowser())
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in new[] {
            "--headless", "--no-sandbox", "--disable-dev-shm-usage",
            "--disable-gpu", "--disable-background-networking", "--no-first-run",
            "--no-default-browser-check", "--disable-extensions",
            "--remote-debugging-address=127.0.0.1", "--remote-debugging-port=0",
            "--user-data-dir=" + profile }
            .Concat(arguments).Append(pageUri.AbsoluteUri))
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException($"Cannot start the {purpose} browser.");
        // Drained so a chatty browser never blocks on a full pipe.
        _ = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(RunTimeout);
        try
        {
            return EvaluateAsync(process, profile, pageUri, promiseExpression, deadline.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"{purpose} browser rendering timed out.");
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or WebSocketException or JsonException)
        {
            throw new InvalidOperationException(
                $"{purpose} browser failed ({exception.GetType().Name}: {exception.Message}; exited={process.HasExited}).", exception);
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { /* Exited meanwhile. */ }
            }
            process.WaitForExit(5000);
            _ = errors;
        }
    }

    private static async Task<string> EvaluateAsync(Process process, string profile, Uri pageUri, string promiseExpression,
        CancellationToken cancellationToken)
    {
        var port = await DevToolsPortAsync(process, profile, cancellationToken);
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        string? socketUrl = null;
        while (socketUrl is null)
        {
            var targets = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{port}/json/list", cancellationToken))?.AsArray() ?? [];
            socketUrl = targets
                .Where(target => (string?)target?["type"] == "page" && (string?)target?["url"] == pageUri.AbsoluteUri)
                .Select(target => (string?)target?["webSocketDebuggerUrl"])
                .FirstOrDefault(url => url is not null);
            if (socketUrl is null) await Task.Delay(25, cancellationToken);
        }

        using var socket = new ClientWebSocket();
        socket.Options.Proxy = null;
        await socket.ConnectAsync(new Uri(socketUrl), cancellationToken);
        // The page may still be loading: wait for the promise to exist, then await it.
        var expression = "new Promise(r=>{const c=()=>(" + promiseExpression + ")?(" + promiseExpression +
                         ").then(r):setTimeout(c,25);c();})";
        for (var id = 1; ; id++)
        {
            var request = JsonSerializer.SerializeToUtf8Bytes(new
            {
                id,
                method = "Runtime.evaluate",
                @params = new { expression, awaitPromise = true, returnByValue = true }
            });
            await socket.SendAsync(request, WebSocketMessageType.Text, true, cancellationToken);
            var reply = await ReceiveReplyAsync(socket, id, cancellationToken);
            if (reply["result"]?["result"]?["value"] is JsonValue value && value.TryGetValue<string>(out var text))
                return text;
            // A navigation that replaced the context ends the call; ask again in the new document.
            var error = reply["error"]?["message"]?.ToString() ?? reply["result"]?["exceptionDetails"]?["text"]?.ToString();
            if (error is null || !error.Contains("context", StringComparison.OrdinalIgnoreCase) || id >= 20)
                throw new InvalidOperationException($"Page evaluation failed: {error ?? "no value"}.");
            await Task.Delay(25, cancellationToken);
        }
    }

    private static async Task<JsonNode> ReceiveReplyAsync(ClientWebSocket socket, int id, CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        while (true)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult received;
            do
            {
                received = await socket.ReceiveAsync(buffer, cancellationToken);
                if (received.MessageType == WebSocketMessageType.Close)
                    throw new WebSocketException("The browser closed the DevTools connection.");
                message.Write(buffer, 0, received.Count);
                if (message.Length > 64L * 1024 * 1024)
                    throw new WebSocketException("The DevTools reply is too large.");
            }
            while (!received.EndOfMessage);
            var node = JsonNode.Parse(message.ToArray());
            // Events (no id) and other replies are skipped.
            if (node?["id"] is JsonValue replyId && replyId.TryGetValue<int>(out var value) && value == id)
                return node;
        }
    }

    /// <summary>The browser writes its chosen port as the first line of DevToolsActivePort in the profile folder.</summary>
    private static async Task<int> DevToolsPortAsync(Process process, string profile, CancellationToken cancellationToken)
    {
        var file = Path.Combine(profile, "DevToolsActivePort");
        while (true)
        {
            if (process.HasExited)
                throw new IOException($"The browser exited (code {process.ExitCode}) before opening DevTools.");
            if (File.Exists(file))
            {
                string? firstLine = null;
                try { firstLine = (await File.ReadAllLinesAsync(file, cancellationToken)).FirstOrDefault(); }
                catch (IOException) { /* Still being written. */ }
                if (int.TryParse(firstLine, out var port) && port > 0)
                    return port;
            }
            await Task.Delay(25, cancellationToken);
        }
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
