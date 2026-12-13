using System.Diagnostics;
using System.Net.Http.Json;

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
    private string? _databasePath;

    public Uri Api { get; private set; } = null!;

    public Uri App { get; private set; } = null!;

    public string Password { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var api = Environment.GetEnvironmentVariable("E2E_API_URL");
        var app = Environment.GetEnvironmentVariable("E2E_APP_URL");
        Password = Environment.GetEnvironmentVariable("E2E_PASSWORD") ?? $"E2e-{Guid.NewGuid():N}";
        if (api is not null && app is not null)
        {
            (Api, App) = (new Uri(api), new Uri(app));
            return;
        }

        (Api, App) = (new Uri(LocalApi), new Uri(LocalApp));
        var root = RepositoryRoot();
        _databasePath = Path.Combine(Path.GetTempPath(), $"dentology-e2e-{Guid.NewGuid():N}.db");
        Start(Path.Combine(root, "Src", "Dentology", "Dentology.API"), LocalApi, new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["ConnectionStrings__Dentology"] = $"Data Source={_databasePath}",
            ["DevSeed__Password"] = Password,
        });
        Start(Path.Combine(root, "Src", "Dentology", "Dentology.Client"), LocalApp, new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
        });
        await WaitUntilUpAsync(new Uri(Api, "health"));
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
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private void Start(string project, string url, Dictionary<string, string> environment)
    {
        var info = new ProcessStartInfo("dotnet", ["run", "--project", project, "--no-launch-profile", "--urls", url])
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
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _processes.Add(process);
    }

    private async Task WaitUntilUpAsync(Uri url)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var deadline = DateTime.UtcNow.AddMinutes(4);
        while (DateTime.UtcNow < deadline)
        {
            if (_processes.FirstOrDefault(p => p.HasExited) is { } stopped)
            {
                throw new InvalidOperationException($"A process of the app stopped with exit code {stopped.ExitCode}.");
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
