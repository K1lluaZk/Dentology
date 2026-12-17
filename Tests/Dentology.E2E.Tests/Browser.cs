using System.Collections.ObjectModel;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;

namespace Dentology.E2E.Tests;

/// <summary>
/// Headless Chrome with the few actions the flows need. Waits poll the page, because Blazor renders after the
/// server answers. <c>E2E_CHROME_BINARY</c> and <c>E2E_CHROMEDRIVER</c> point at a specific Chrome and driver;
/// otherwise Selenium Manager finds them. <c>E2E_HEADED=1</c> shows the window.
/// </summary>
public sealed class Browser : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private readonly ChromeDriver _driver;
    private readonly Uri _app;

    public Browser(Uri app, string downloads)
    {
        _app = app;
        var options = new ChromeOptions();
        if (Environment.GetEnvironmentVariable("E2E_HEADED") != "1")
        {
            options.AddArgument("--headless=new");
        }

        options.AddArguments("--no-sandbox", "--disable-dev-shm-usage", "--window-size=1440,1000", "--lang=es-DO");
        options.AddUserProfilePreference("download.default_directory", downloads);
        options.AddUserProfilePreference("download.prompt_for_download", false);
        options.AddUserProfilePreference("profile.default_content_setting_values.automatic_downloads", 1);
        if (Environment.GetEnvironmentVariable("E2E_CHROME_BINARY") is { } binary)
        {
            options.BinaryLocation = binary;
        }

        var service = Environment.GetEnvironmentVariable("E2E_CHROMEDRIVER") is { } driver
            ? ChromeDriverService.CreateDefaultService(Path.GetDirectoryName(driver), Path.GetFileName(driver))
            : ChromeDriverService.CreateDefaultService();
        service.SuppressInitialDiagnosticInformation = true;
        service.HideCommandPromptWindow = true;
        _driver = new ChromeDriver(service, options);
    }

    public void Go(string path) => _driver.Navigate().GoToUrl(new Uri(_app, path));

    /// <summary>Opens <paramref name="path"/>; the app sends the user to the sign-in page first.</summary>
    public void SignIn(string email, string password, string path)
    {
        Go(path);
        Type("input[type=email]", email);
        Type("input[autocomplete=current-password]", password);
        Click("button[type=submit]");
        WaitUntil(() => !_driver.Url.Contains("login", StringComparison.OrdinalIgnoreCase) && _driver.FindElements(By.CssSelector("main h1")).Count > 0, "sign-in");
    }

    /// <summary>The first visible element matching <paramref name="css"/> whose text contains <paramref name="text"/>.</summary>
    public IWebElement Find(string css, string? text = null) => WaitFor(() => FindAll(css)
        .FirstOrDefault(e => e.Displayed && (text is null || e.Text.Contains(text, StringComparison.Ordinal))), $"{css} \"{text}\"");

    public ReadOnlyCollection<IWebElement> FindAll(string css) => _driver.FindElements(By.CssSelector(css));

    public void Click(string css, string? text = null) => Retry(() => Find(css, text).Click());

    /// <summary>Replaces the input's text and leaves the field, so Blazor's @bind (change event) sees it.</summary>
    public void Type(string css, string value, string? within = null) => Retry(() =>
    {
        var input = within is null ? Find(css) : Find(within).FindElement(By.CssSelector(css));
        input.Clear();
        input.SendKeys(value + Keys.Tab);
    });

    /// <summary>
    /// Sets the first select matching <paramref name="css"/> that has an option containing the text, or the first
    /// matching date/time input, the way a user's pick does.
    /// </summary>
    public void Pick(string css, string optionTextOrValue) => WaitFor(() => (bool?)_driver.ExecuteScript(
        """
        const [css, wanted] = arguments;
        for (const el of document.querySelectorAll(css)) {
            const option = el.tagName === 'SELECT' ? [...el.options].find(o => o.text.includes(wanted)) : null;
            if (el.tagName === 'SELECT' && !option) continue;
            el.value = option ? option.value : wanted;
            el.dispatchEvent(new Event('input', { bubbles: true }));
            el.dispatchEvent(new Event('change', { bubbles: true }));
            return true;
        }
        return null;
        """,
        css,
        optionTextOrValue), $"{css} with \"{optionTextOrValue}\"");

    /// <summary>Types one value into each matching input, in order.</summary>
    public void TypeEach(string css, params string[] values) => Retry(() =>
    {
        var inputs = FindAll(css).Where(e => e.Displayed).ToList();
        if (inputs.Count < values.Length)
        {
            throw new NoSuchElementException($"{values.Length} × {css}");
        }

        for (var i = 0; i < values.Length; i++)
        {
            inputs[i].Clear();
            inputs[i].SendKeys(values[i] + Keys.Tab);
        }
    });

    public string Text(string css) => Find(css).Text;

    public void WaitUntil(Func<bool> condition, string what) => WaitFor(() => condition() ? true : (bool?)null, what);

    public T WaitFor<T>(Func<T?> probe, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        Exception? last = null;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (probe() is { } value)
                {
                    return value;
                }
            }
            catch (Exception e) when (e is WebDriverException or InvalidOperationException)
            {
                last = e;
            }

            Thread.Sleep(150);
        }

        throw new TimeoutException($"Waited {Timeout.TotalSeconds:0} s for {what} at {_driver.Url}.", last);
    }

    /// <summary>JavaScript errors the page logged (Blazor's unhandled exceptions end up here).</summary>
    public IReadOnlyList<string> SevereLogs()
        => [.. _driver.Manage().Logs.GetLog(LogType.Browser)
            .Where(l => l.Level == LogLevel.Severe
                && !l.Message.Contains("401", StringComparison.Ordinal)
                && !l.Message.Contains("dotnet-browser-tools/hot-reload-settings.json", StringComparison.Ordinal))
            .Select(l => l.Message)];

    public void Screenshot(string path) => _driver.GetScreenshot().SaveAsFile(path);

    public void Dispose() => _driver.Quit();

    /// <summary>Blazor may re-render between finding and using an element; try again on a stale one.</summary>
    private void Retry(Action action) => WaitFor(() =>
    {
        action();
        return true;
    }, "action");
}
