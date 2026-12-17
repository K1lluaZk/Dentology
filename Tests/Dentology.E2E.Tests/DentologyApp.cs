using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.NetworkInformation;

namespace Dentology.E2E.Tests;

/// <summary>
/// The running app under test. With <c>E2E_API_URL</c> and <c>E2E_APP_URL</c> it uses an app that is already
/// running (QA); otherwise it starts the API (fresh SQLite file, demo data) and the SPA from the repository.
/// The demo users' password comes from <c>E2E_PASSWORD</c>, or is random for a local run.
/// </summary>
public sealed class DentologyApp : IAsyncLifetime
{
    /// <summary>The ports the SPA's appsettings.json and the API's Development CORS settings expect.</summary>
    private const string LocalApi = "http://localhost:5114";
    private const string LocalApp = "http://localhost:5044";

    private readonly List<Process> _processes = [];
    private readonly ConcurrentQueue<string> _processOutput = new();
    private string? _databasePath;

    public Uri Api { get; private set; } = null!;

    public Uri App { get; private set; } = null!;

    public string Password { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var api = Environment.GetEnvironmentVariable("E2E_API_URL");
        var app = Environment.GetEnvironmentVariable("E2E_APP_URL");
        var configuredPassword = Environment.GetEnvironmentVariable("E2E_PASSWORD");
        if ((api is null) != (app is null))
        {
            throw new InvalidOperationException("Set both E2E_API_URL and E2E_APP_URL, or neither.");
        }

        if (api is not null && app is not null)
        {
            Password = !string.IsNullOrWhiteSpace(configuredPassword)
                ? configuredPassword
                : throw new InvalidOperationException("Set E2E_PASSWORD when testing an already-running API and SPA.");
            (Api, App) = (new Uri(api), new Uri(app));
            return;
        }

        Password = configuredPassword ?? $"E2e-{Guid.NewGuid():N}";
        (Api, App) = (new Uri(LocalApi), new Uri(LocalApp));
        EnsurePortIsAvailable(Api);
        EnsurePortIsAvailable(App);
        var root = RepositoryRoot();
        _databasePath = Path.Combine(Path.GetTempPath(), $"dentology-e2e-{Guid.NewGuid():N}.db");
        Start(Path.Combine(root, "Src", "Dentology", "Dentology.API"), LocalApi, true, true, new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["ConnectionStrings__Dentology"] = $"Data Source={_databasePath}",
            ["DevSeed__Password"] = Password,
            ["Logging__EventLog__LogLevel__Default"] = "None",
        });
        Start(Path.Combine(root, "Src", "Dentology", "Dentology.Client"), LocalApp, false, false, new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
        });
        await WaitUntilUpAsync(new Uri(Api, "health"));
        if (!File.Exists(_databasePath))
        {
            throw new InvalidOperationException("The E2E API did not create its temporary SQLite database; refusing to send demo credentials to another app.");
        }

        await WaitUntilUpAsync(App);
    }

    public Task DisposeAsync()
    {
        foreach (var process in _processes)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(10_000);
            }

            process.Dispose();
        }

        if (_databasePath is not null)
        {
            foreach (var file in Directory.GetFiles(Path.GetDirectoryName(_databasePath)!, Path.GetFileName(_databasePath) + "*"))
            {
                File.Delete(file);
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>A client of the API signed in as a demo user ("admin@dentology.local"…).</summary>
    public async Task<HttpClient> SignedInAsync(string email)
    {
        var client = new HttpClient { BaseAddress = Api };
        var response = await client.PostAsJsonAsync("api/auth/login", new { email, password = Password });
        if (!response.IsSuccessStatusCode)
        {
            var details = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"Sign-in for '{email}' failed with {(int)response.StatusCode}: {details}");
        }

        var token = (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private void Start(string project, string url, bool noBuild, bool noRestore, Dictionary<string, string> environment)
    {
        var arguments = new List<string> { "run", "--project", project, "--no-launch-profile" };
        if (noBuild)
        {
            arguments.Add("--no-build");
        }

        if (noRestore)
        {
            arguments.Add("--no-restore");
        }

        arguments.AddRange(["--urls", url]);
        var info = new ProcessStartInfo("dotnet", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var (key, value) in environment)
        {
            info.Environment[key] = value;
        }

        var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {project}.");
        process.OutputDataReceived += (_, line) => AddProcessOutput(project, line.Data);
        process.ErrorDataReceived += (_, line) => AddProcessOutput(project, line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _processes.Add(process);
    }

    private void AddProcessOutput(string project, string? line)
    {
        if (line is not null)
        {
            _processOutput.Enqueue($"[{Path.GetFileName(project)}] {line}");
        }
    }

    private static void EnsurePortIsAvailable(Uri endpoint)
    {
        var port = endpoint.Port;
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener => listener.Port == port))
        {
            throw new InvalidOperationException(
                $"Cannot start the local E2E app because port {port} is already in use. Stop that app, or set both E2E_API_URL and E2E_APP_URL with E2E_PASSWORD to test a running app.");
        }
    }

    private async Task WaitUntilUpAsync(Uri url)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var deadline = DateTime.UtcNow.AddMinutes(4);
        while (DateTime.UtcNow < deadline)
        {
            if (_processes.FirstOrDefault(p => p.HasExited) is { } stopped)
            {
                var output = string.Join(Environment.NewLine, _processOutput.ToArray().TakeLast(20));
                throw new InvalidOperationException(
                    $"A process of the app stopped with exit code {stopped.ExitCode} while waiting for {url}.{Environment.NewLine}{output}");
            }

            try
            {
                if ((await http.GetAsync(url)).IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                // Not listening yet.
            }

            await Task.Delay(1000);
        }

        throw new TimeoutException($"{url} did not answer in 4 minutes.");
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Directory.Packages.props")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
