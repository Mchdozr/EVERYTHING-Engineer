using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LinkedInJobBot.Core.Configuration;
using LinkedInJobBot.Core.Models;
using LinkedInJobBot.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedInJobBot.LinkedIn;

public sealed class LinkedInJobAutomation : ILinkedInJobAutomation, IAsyncDisposable
{
    private readonly JobBotOptions _options;
    private readonly ILogger<LinkedInJobAutomation> _logger;
    private readonly string _browserDataPath;
    private IPlaywright? _playwright;
    private IBrowserContext? _context;
    private IPage? _page;
    private readonly Random _random = new();

    public LinkedInJobAutomation(IOptions<JobBotOptions> options, ILogger<LinkedInJobAutomation> logger)
    {
        _options = options.Value;
        _logger = logger;
        _browserDataPath = Path.IsPathRooted(_options.BrowserDataPath)
            ? _options.BrowserDataPath
            : Path.GetFullPath(_options.BrowserDataPath);
        Directory.CreateDirectory(_browserDataPath);
    }

    public async Task EnsureLoggedInAsync(CancellationToken cancellationToken = default)
    {
        await EnsureBrowserAsync();
        await _page!.GotoAsync("https://www.linkedin.com/feed/", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 60000 });

        if (_page.Url.Contains("/login", StringComparison.OrdinalIgnoreCase) ||
            _page.Url.Contains("/checkpoint", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("LinkedIn oturumu yok. Tarayicida manuel giris yapin (max 6 dk)");
            await _page.GotoAsync("https://www.linkedin.com/login", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
            await WaitForLoginAsync(cancellationToken);
        }
        else
        {
            _logger.LogInformation("LinkedIn oturumu aktif.");
        }

        await EnsureUiLanguageAsync();
    }

    private async Task EnsureUiLanguageAsync()
    {
        var locale = _options.LinkedInLocale;
        await _page!.GotoAsync(WithLocale("https://www.linkedin.com/feed/", locale),
            new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });
        await HumanDelayAsync(1000, 1500);
        _logger.LogInformation("LinkedIn dili ayarlandi: {Locale}", locale);
    }

    public async Task ForceInterfaceLanguageAsync(CancellationToken cancellationToken = default)
    {
        await EnsureBrowserAsync();
        await _page!.GotoAsync("https://www.linkedin.com/mypreferences/d/language",
            new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 60000 });
        await HumanDelayAsync(2500, 3500);

        // Tanılama: dil ayar sayfasının DOM'unu dök
        try
        {
            var dump = await _page.EvaluateAsync<string>(@"() => {
                const out = {};
                out.url = location.href;
                out.selects = [...document.querySelectorAll('select')].map(s => ({
                    name: s.name || s.id || '',
                    options: [...s.options].map(o => ({ value: o.value, text: o.textContent.trim(), selected: o.selected }))
                }));
                out.buttons = [...document.querySelectorAll('button, [role=button], a')].map(b => ({
                    tag: b.tagName.toLowerCase(),
                    text: (b.innerText || b.textContent || '').trim().slice(0, 40),
                    aria: b.getAttribute('aria-label') || ''
                })).filter(b => b.text || b.aria).slice(0, 60);
                out.radios = [...document.querySelectorAll('input[type=radio]')].map(r => ({
                    value: r.value, checked: r.checked, aria: r.getAttribute('aria-label') || '', name: r.name || ''
                }));
                return JSON.stringify(out, null, 2);
            }");
            var dir = Path.Combine(Path.GetDirectoryName(_browserDataPath) ?? _browserDataPath, "logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"lang-settings-{DateTime.Now:HHmmss}.json");
            await File.WriteAllTextAsync(path, dump, cancellationToken);
            _logger.LogWarning("Dil ayar DOM dump: {Path}", path);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Dil ayar DOM dump alinamadi");
        }

        // İngilizce seç (dropdown veya select)
        try
        {
            var select = _page.Locator("select").First;
            if (await select.CountAsync() > 0)
            {
                await select.SelectOptionAsync(new SelectOptionValue { Label = "English" });
                _logger.LogInformation("Dil select ile English secildi");
                await HumanDelayAsync(1500, 2500);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Dil select ile secilemedi");
        }
    }

    public async Task<IReadOnlyList<JobListing>> SearchJobsAsync(string keyword, CancellationToken cancellationToken = default)
    {
        await EnsureBrowserAsync();
        var encoded = Uri.EscapeDataString(keyword);
        var allJobs = new Dictionary<string, JobListing>(StringComparer.OrdinalIgnoreCase);

        for (var pageIndex = 0; pageIndex < Math.Max(1, _options.SearchPages); pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = pageIndex * 25;
            var url = WithLocale(
                $"https://www.linkedin.com/jobs/search/?keywords={encoded}&location={Uri.EscapeDataString(_options.Location)}&geoId={_options.GeoId}&f_AL=true&f_TPR=r{_options.JobAgeSeconds}&sortBy=DD&start={start}",
                _options.LinkedInLocale);

            _logger.LogInformation("Arama sayfasi aciliyor: {Keyword} (sayfa {Page})", keyword, pageIndex + 1);
            try
            {
                await _page!.GotoAsync(
                    url,
                    new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 45000 });
            }
            catch (TimeoutException)
            {
                _logger.LogWarning("{Keyword} sayfa {Page} yukleme zaman asimi", keyword, pageIndex + 1);
            }

            await HumanDelayAsync(1800, 2800);
            try
            {
                await _page!.Locator("a[href*='/jobs/view/']").First.WaitForAsync(
                    new LocatorWaitForOptions { Timeout = 12000 });
            }
            catch (TimeoutException)
            {
                _logger.LogWarning("{Keyword} için sayfa {Page} ilan listesi yüklenemedi", keyword, pageIndex + 1);
                continue;
            }

            await ScrollJobListAsync(cancellationToken);
            var pageJobs = await ScrapeJobsFromPageAsync();
            var previousCount = allJobs.Count;
            foreach (var job in pageJobs)
            {
                allJobs[job.Id] = job;
            }

            _logger.LogInformation(
                "{Keyword} sayfa {Page}: {Count} ilan, {NewCount} yeni",
                keyword,
                pageIndex + 1,
                pageJobs.Count,
                allJobs.Count - previousCount);

            if (pageJobs.Count == 0 || allJobs.Count == previousCount)
            {
                break;
            }
        }

        return allJobs.Values.ToList();
    }

    public async Task EnrichJobDetailsAsync(
        JobListing job,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await EnsureBrowserAsync();

        try
        {
            await _page!.GotoAsync(
                WithLocale(job.Url, _options.LinkedInLocale),
                new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 45000 });
            await HumanDelayAsync(1200, 2000);

            var main = _page.Locator("main").First;
            if (await main.CountAsync() > 0)
            {
                job.Description = await main.InnerTextAsync(
                    new LocatorInnerTextOptions { Timeout = 8000 });
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "İlan detayı alınamadı: {JobId}", job.Id);
        }
    }

    public async Task<JobApplicationResult> ApplyToJobAsync(
        JobListing job,
        CandidateProfile profile,
        string cvPath,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        await EnsureBrowserAsync();

        if (dryRun)
        {
            return new JobApplicationResult
            {
                Job = job,
                Status = ApplicationStatus.DryRun,
                Message = "Dry-run modu: başvuru simüle edildi"
            };
        }

        try
        {
            await NavigateToJobPageAsync(job);
            await HumanDelayAsync(3000, 5000);

            if (!await ClickEasyApplyButtonAsync())
            {
                _logger.LogWarning("Easy Apply bulunamadi, alternatif yontem deneniyor: {Title}", job.Title);
                if (!await TryJsClickEasyApplyAsync())
                {
                    await SaveDebugScreenshotAsync(job.Id, "no-easy-apply-button");
                    return new JobApplicationResult
                    {
                        Job = job,
                        Status = ApplicationStatus.SkippedExternalApply,
                        Message = "Easy Apply bulunamadi"
                    };
                }
            }

            await HumanDelayAsync(1500, 2500);
            await WaitForEasyApplyModalAsync();

            var modalOpen = await ModalScope().CountAsync() > 0;
            if (!modalOpen)
            {
                await DumpModalDomAsync(job.Id);
                await SaveDebugScreenshotAsync(job.Id, "modal-acilmadi");
                return new JobApplicationResult
                {
                    Job = job,
                    Status = ApplicationStatus.Failed,
                    Message = "Easy Apply modalı açılmadı"
                };
            }

            for (var step = 0; step < 12; step++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogInformation("Easy Apply adımı işleniyor: {Step}", step + 1);
                await HandleFileUploadAsync(cvPath);
                await HandleCommonQuestionsAsync(profile);
                await HumanDelayAsync(1000, 1800);

                if (_options.StopBeforeSubmit && await IsSubmitReadyAsync())
                {
                    _logger.LogInformation("TEST modu: gönderim adımına ulaşıldı, submit yapılmadı → {Title}", job.Title);
                    await CloseModalAsync();
                    return new JobApplicationResult
                    {
                        Job = job,
                        Status = ApplicationStatus.DryRun,
                        Message = "TEST: Tüm adımlar geçildi, gönderim hazır (submit atlandı)"
                    };
                }

                if (await ClickModalSubmitAsync())
                {
                    if (!await WaitForSubmissionConfirmationAsync())
                    {
                        await SaveDebugScreenshotAsync(job.Id, "submit-dogrulanamadi");
                        return new JobApplicationResult
                        {
                            Job = job,
                            Status = ApplicationStatus.Failed,
                            Message = "Submit tıklandı ancak başvuru onayı doğrulanamadı"
                        };
                    }

                    return new JobApplicationResult
                    {
                        Job = job,
                        Status = ApplicationStatus.Applied,
                        Message = "Easy Apply ile basvuruldu"
                    };
                }

                if (await ClickModalNextAsync() || await TryJsClickModalPrimaryAsync(isSubmit: false))
                {
                    continue;
                }

                if (!_options.StopBeforeSubmit && await TryJsClickModalPrimaryAsync(isSubmit: true))
                {
                    if (!await WaitForSubmissionConfirmationAsync())
                    {
                        await SaveDebugScreenshotAsync(job.Id, "submit-js-dogrulanamadi");
                        return new JobApplicationResult
                        {
                            Job = job,
                            Status = ApplicationStatus.Failed,
                            Message = "JS submit tıklandı ancak başvuru onayı doğrulanamadı"
                        };
                    }

                    return new JobApplicationResult
                    {
                        Job = job,
                        Status = ApplicationStatus.Applied,
                        Message = "Easy Apply ile basvuruldu (JS)"
                    };
                }

                break;
            }

            await DumpModalDomAsync(job.Id);
            await SaveDebugScreenshotAsync(job.Id, "adimlar-tamamlanamadi");
            return new JobApplicationResult
            {
                Job = job,
                Status = ApplicationStatus.Failed,
                Message = "Easy Apply adımları tamamlanamadı"
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Başvuru hatası: {Job}", job.Title);
            return new JobApplicationResult
            {
                Job = job,
                Status = ApplicationStatus.Failed,
                Message = ex.Message
            };
        }
    }

    private async Task<List<JobListing>> ScrapeJobsFromPageAsync()
    {
        var json = await _page!.EvaluateAsync<string>(@"() => {
            const results = [];
            const seen = new Set();
            const anchors = document.querySelectorAll('a[href*=""/jobs/view/""]');

            for (const a of anchors) {
                const match = a.href.match(/jobs\/view\/(\d+)/);
                if (!match) continue;
                const id = match[1];
                if (seen.has(id)) continue;
                seen.add(id);

                const card = a.closest('li, div.job-card-container, div.base-card, div.scaffold-layout__list-item') || a.parentElement;
                const cardText = card ? card.innerText : a.innerText;
                const lines = cardText.split('\n').map(x => x.trim()).filter(Boolean);
                const title = (a.innerText || lines[0] || '').trim();
                const company = lines.find(l => l !== title && l.length > 1) || '';

                results.push({ id, title, company, url: a.href.split('?')[0], description: cardText.slice(0, 500) });
                if (results.length >= 30) break;
            }
            return JSON.stringify(results);
        }");

        var scraped = JsonSerializer.Deserialize<List<ScrapedJob>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        return scraped
            .Where(j => !string.IsNullOrWhiteSpace(j.Title))
            .Select(j => new JobListing
            {
                Id = j.Id ?? string.Empty,
                Title = j.Title ?? string.Empty,
                Company = j.Company ?? string.Empty,
                Url = j.Url ?? string.Empty,
                Description = j.Description ?? string.Empty,
                IsEasyApply = true
            })
            .ToList();
    }

    private async Task EnsureBrowserAsync()
    {
        if (_context is not null && _page is not null)
        {
            return;
        }

        _logger.LogInformation("Chromium baslatiliyor");
        _playwright = await Playwright.CreateAsync();
        _context = await _playwright.Chromium.LaunchPersistentContextAsync(_browserDataPath, new BrowserTypeLaunchPersistentContextOptions
        {
            Headless = false,
            SlowMo = 50,
            ViewportSize = new ViewportSize { Width = 1400, Height = 900 },
            Locale = "en-US",
            TimezoneId = "Europe/Istanbul",
            ExtraHTTPHeaders = new Dictionary<string, string>
            {
                ["Accept-Language"] = "en-US,en;q=0.9,tr-TR;q=0.8,tr;q=0.7"
            }
        });

        await ForceEnglishCookieAsync();

        _page = _context.Pages.FirstOrDefault() ?? await _context.NewPageAsync();
    }

    private async Task ForceEnglishCookieAsync()
    {
        try
        {
            await _context!.AddCookiesAsync(
            [
                new Cookie { Name = "lang", Value = "v=2&lang=en-us", Domain = ".linkedin.com", Path = "/" }
            ]);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "lang cookie ayarlanamadi");
        }
    }

    private async Task WaitForLoginAsync(CancellationToken cancellationToken)
    {
        for (var i = 0; i < 180; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_page!.Url.Contains("/login", StringComparison.OrdinalIgnoreCase) &&
                !_page.Url.Contains("/checkpoint", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("LinkedIn oturumu açıldı.");
                return;
            }

            await Task.Delay(2000, cancellationToken);
        }

        throw new InvalidOperationException("LinkedIn girişi zaman aşımına uğradı.");
    }

    private async Task ScrollJobListAsync(CancellationToken cancellationToken)
    {
        for (var i = 0; i < 5; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await _page!.EvaluateAsync("window.scrollBy(0, window.innerHeight * 0.8)");
            await HumanDelayAsync(600, 1200);
        }
    }

    private const string ModalSelector =
        ".jobs-easy-apply-modal, div[data-test-modal], div[role='dialog'], div[role='alertdialog'], .artdeco-modal";

    private ILocator ModalScope()
    {
        var markedModal = _page!.Locator("[data-jobbot-modal='true']");
        var legacyModal = _page!.Locator(ModalSelector);
        var sduiModal = _page.Locator("[role='progressbar']").Last
            .Locator("xpath=ancestor::*[.//input and .//*[normalize-space(text())='İleri']][1]");

        return markedModal.Or(legacyModal).Or(sduiModal).Last;
    }

    private async Task HandleFileUploadAsync(string cvPath)
    {
        var fileInput = _page!.Locator("input[type='file']").Last;
        if (await fileInput.CountAsync() > 0 && File.Exists(cvPath))
        {
            if (!string.IsNullOrWhiteSpace(await fileInput.InputValueAsync()))
            {
                return;
            }

            await fileInput.SetInputFilesAsync(cvPath);
            _logger.LogInformation("CV yüklendi: {CvPath}", cvPath);
            await HumanDelayAsync(1000, 1800);
            return;
        }

        var uploadText = _page.GetByText(
            new Regex("^(CV yükle|Özgeçmiş yükle|Upload resume|Upload CV)$", RegexOptions.IgnoreCase));
        var uploadCount = await uploadText.CountAsync();
        for (var i = uploadCount - 1; i >= 0; i--)
        {
            var candidate = uploadText.Nth(i);
            if (!await candidate.IsVisibleAsync())
            {
                continue;
            }

            var fileChooser = await _page.RunAndWaitForFileChooserAsync(
                () => candidate.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 3000 }));
            await fileChooser.SetFilesAsync(cvPath);
            _logger.LogInformation("CV dosya seçici ile yüklendi: {CvPath}", cvPath);
            await HumanDelayAsync(1000, 1800);
            return;
        }
    }

    private async Task HandleCommonQuestionsAsync(CandidateProfile profile)
    {
        var modal = ModalScope();
        if (await modal.CountAsync() == 0)
        {
            return;
        }

        var textInputs = await modal
            .Locator("input:not([type='hidden']):not([type='file']):not([type='radio']):not([type='checkbox'])")
            .AllAsync();
        foreach (var input in textInputs)
        {
            try
            {
                if (!await input.IsVisibleAsync() || !string.IsNullOrWhiteSpace(await input.InputValueAsync()))
                {
                    continue;
                }

                var context = await input.EvaluateAsync<string>(@"el => {
                    const label = el.labels?.[0]?.innerText || '';
                    const parent = el.closest('div')?.innerText || '';
                    return `${el.type} ${el.name} ${el.autocomplete} ${el.getAttribute('aria-label') || ''} ${label} ${parent}`.toLowerCase();
                }");

                if (context.Contains("phone") || context.Contains("telefon") || context.Contains("tel"))
                {
                    await input.FillAsync(NormalizePhone(profile.Phone));
                }
                else if (context.Contains("gpa") || context.Contains("grade point"))
                {
                    await input.FillAsync(_options.Gpa.ToString("0.00", CultureInfo.InvariantCulture));
                }
                else if (context.Contains("salary") || context.Contains("maaş") || context.Contains("maas"))
                {
                    await input.FillAsync(_options.ExpectedMonthlyNetSalary.ToString(CultureInfo.InvariantCulture));
                }
                else if (context.Contains("experience") || context.Contains("deneyim"))
                {
                    await input.FillAsync(_options.YearsOfExperience.ToString(CultureInfo.InvariantCulture));
                }
                else if (context.Contains("email") || context.Contains("e-posta"))
                {
                    await input.FillAsync(profile.Email);
                }
                else if (context.Contains("name") || context.Contains("ad soyad"))
                {
                    await input.FillAsync(profile.FullName);
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Metin alanı doldurulamadı");
            }
        }

        var selects = await modal.Locator("select").AllAsync();
        foreach (var select in selects)
        {
            var options = await select.Locator("option").AllAsync();
            var currentValue = await select.InputValueAsync();
            var context = await select.EvaluateAsync<string>(@"el => {
                const label = el.labels?.[0]?.innerText || '';
                const parent = el.closest('div')?.innerText || '';
                return `${el.name} ${el.getAttribute('aria-label') || ''} ${label} ${parent}`.toLowerCase();
            }");

            if (context.Contains("english") || context.Contains("ingilizce"))
            {
                try
                {
                    await select.SelectOptionAsync(
                        new SelectOptionValue { Label = _options.EnglishProficiency });
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "İngilizce seviyesi seçilemedi");
                }
            }
            else if (options.Count > 1 &&
                     (string.IsNullOrWhiteSpace(currentValue) ||
                      currentValue.Equals("none", StringComparison.OrdinalIgnoreCase)))
            {
                await select.SelectOptionAsync(new SelectOptionValue { Index = 1 });
            }
        }

        var questionText = (await modal.InnerTextAsync()).ToLowerInvariant();
        var preferNo = questionText.Contains("sponsor") ||
                       questionText.Contains("sponsorluk") ||
                       questionText.Contains("visa");
        var preferredAnswers = preferNo
            ? new[] { "No", "Hayır", "Hayir" }
            : new[] { "Yes", "Evet" };

        var radioInputs = modal.Locator("input[type='radio']");
        var radioCount = await radioInputs.CountAsync();
        if (radioCount > 0 && !await radioInputs.EvaluateAllAsync<bool>(
                "radios => radios.some(r => r.checked)"))
        {
            for (var i = 0; i < radioCount; i++)
            {
                var radio = radioInputs.Nth(i);
                var optionText = await radio.EvaluateAsync<string>(
                    "el => (el.labels?.[0]?.innerText || el.parentElement?.innerText || '').trim()");
                if (!preferredAnswers.Any(answer =>
                        optionText.Equals(answer, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                try
                {
                    await radio.CheckAsync(new LocatorCheckOptions { Force = true, Timeout = 2000 });
                    break;
                }
                catch (Exception)
                {
                    await radio.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 2000 });
                    break;
                }
            }
        }

        var roleRadios = modal.Locator("[role='radio']");
        var roleRadioCount = await roleRadios.CountAsync();
        for (var i = 0; i < roleRadioCount; i++)
        {
            var radio = roleRadios.Nth(i);
            if (await radio.GetAttributeAsync("aria-checked") == "true")
            {
                break;
            }

            var optionText = (await radio.InnerTextAsync()).Trim();
            if (preferredAnswers.Any(answer =>
                    optionText.Equals(answer, StringComparison.OrdinalIgnoreCase)))
            {
                await radio.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 2000 });
                break;
            }
        }
    }

    private static string NormalizePhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.StartsWith("90", StringComparison.Ordinal) && digits.Length > 10
            ? digits[2..]
            : digits;
    }

    private static async Task<bool> IsVisibleAsync(ILocator locator, float timeoutMs)
    {
        try
        {
            await locator.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = timeoutMs
            });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private async Task NavigateToJobPageAsync(JobListing job)
    {
        var baseUrl = job.Url.Split('?')[0].TrimEnd('/');
        var url = WithLocale(baseUrl, _options.LinkedInLocale);

        await _page!.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 90000 });

        try
        {
            await _page.Locator(".jobs-details, .job-view-layout, div.scaffold-layout__detail, main").First
                .WaitForAsync(new LocatorWaitForOptions { Timeout = 15000 });
        }
        catch (TimeoutException)
        {
            _logger.LogWarning("Ilan detay paneli gec yuklendi: {Url}", url);
        }

        await _page.EvaluateAsync("window.scrollTo(0, 0)");
    }

    private async Task WaitForEasyApplyModalAsync()
    {
        try
        {
            var modalHeader = _page!.GetByText(
                new Regex("için başvuru yap|apply to", RegexOptions.IgnoreCase));
            var modalSignal = _page.Locator(ModalSelector)
                .Or(_page.Locator("[role='progressbar']"))
                .Or(modalHeader)
                .Last;
            await modalSignal.WaitForAsync(
                new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
            await MarkSduiModalAsync();
        }
        catch (TimeoutException)
        {
            _logger.LogDebug("Easy Apply modali hemen acilmadi");
        }
    }

    private async Task MarkSduiModalAsync()
    {
        await _page!.EvaluateAsync(@"() => {
            const progress = document.querySelector('[role=""progressbar""]');
            const action = [...document.querySelectorAll('button, [role=""button""], div, span')]
                .find(el => {
                    const text = (el.innerText || el.textContent || '').trim().toLocaleLowerCase('tr-TR');
                    return ['ileri', 'sonraki', 'devam', 'incele', 'next', 'continue', 'review']
                        .includes(text);
                });

            let first = progress;
            let second = action;
            if (!first || !second) {
                const headers = [...document.querySelectorAll('h1, h2, h3, div, span')]
                    .filter(el => {
                        const text = (el.innerText || el.textContent || '').trim().toLocaleLowerCase('tr-TR');
                        return text.length < 120 &&
                            (text.includes('için başvuru yap') || text.startsWith('apply to'));
                    });
                first = headers[headers.length - 1];
                second = document.querySelector('input[type=""file""]') ||
                    [...document.querySelectorAll('input')].find(el => el.type !== 'hidden');
            }
            if (!first || !second) return;

            let root = first;
            while (root && !root.contains(second)) root = root.parentElement;
            if (root) root.setAttribute('data-jobbot-modal', 'true');
        }");
    }

    private async Task DumpModalDomAsync(string jobId)
    {
        try
        {
            var dump = await _page!.EvaluateAsync<string>(@"() => {
                const out = {};
                out.url = location.href;
                out.frames = [...document.querySelectorAll('iframe')].map(f => ({ src: f.src, id: f.id, cls: f.className }));
                const roleEls = [...document.querySelectorAll('[role]')].slice(0, 40).map(e => ({
                    tag: e.tagName.toLowerCase(), role: e.getAttribute('role'),
                    cls: (e.className || '').toString().slice(0, 120),
                    id: e.id || ''
                }));
                out.roleEls = roleEls;
                const modalish = [...document.querySelectorAll('*')].filter(e => {
                    const c = (e.className || '').toString().toLowerCase();
                    const id = (e.id || '').toLowerCase();
                    return (c.includes('modal') || c.includes('dialog') || c.includes('apply') || id.includes('modal') || id.includes('apply'))
                        && e.tagName !== 'STYLE' && e.tagName !== 'SCRIPT';
                }).slice(0, 40).map(e => ({
                    tag: e.tagName.toLowerCase(),
                    cls: (e.className || '').toString().slice(0, 140),
                    id: e.id || '',
                    role: e.getAttribute('role') || ''
                }));
                out.modalish = modalish;
                return JSON.stringify(out, null, 2);
            }");

            var dir = Path.Combine(Path.GetDirectoryName(_browserDataPath) ?? _browserDataPath, "logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"dom-dump-{jobId}-{DateTime.Now:HHmmss}.json");
            await File.WriteAllTextAsync(path, dump);
            _logger.LogWarning("DOM dump: {Path}", path);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DOM dump alinamadi");
        }
    }

    private async Task CloseModalAsync()
    {
        try
        {
            await _page!.Keyboard.PressAsync("Escape");
            await HumanDelayAsync(800, 1200);
            // "Discard" onay diyaloğu çıkarsa yapısal olarak kapat
            var discard = _page.Locator("button[data-control-name='discard_application_confirm_btn'], button[data-test-dialog-primary-btn]").First;
            if (await discard.CountAsync() > 0 && await discard.IsVisibleAsync())
            {
                await discard.ClickAsync(new LocatorClickOptions { Timeout = 3000 });
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Modal kapatilamadi");
        }
    }

    private async Task<bool> ClickEasyApplyButtonAsync()
    {
        // Dilden bağımsız yapısal seçiciler (class/data-attr) — en güvenilir yöntem
        string[] structuralSelectors =
        [
            "button.jobs-apply-button",
            ".jobs-apply-button--top-card button.jobs-apply-button",
            "button[data-live-test-job-apply-button]",
            ".jobs-s-apply button",
            ".jobs-apply-button"
        ];

        foreach (var selector in structuralSelectors)
        {
            if (await ClickFirstVisibleAsync(selector, 3000))
            {
                _logger.LogInformation("Easy Apply tiklandi (yapisal): {Selector}", selector);
                return true;
            }
        }

        // Metin tabanlı yedek (artdeco span text)
        if (await ClickArtdecoTextButtonAsync(isEasyApply: true))
        {
            return true;
        }

        // aria-label yedekleri (çok dilli)
        string[] labelSelectors =
        [
            "button[aria-label^='Easy Apply']",
            "button[aria-label*='Easy Apply to']",
            "button[aria-label^='LinkedIn Apply']",
            "button[aria-label*='Apply to']",
            "button[aria-label*='Kolay']",
            "button[aria-label*='আবেদন']"
        ];

        foreach (var selector in labelSelectors)
        {
            if (await ClickFirstVisibleAsync(selector, 2000))
            {
                _logger.LogInformation("Easy Apply tiklandi (aria): {Selector}", selector);
                return true;
            }
        }

        return false;
    }

    private async Task<bool> ClickFirstVisibleAsync(string selector, float timeoutMs, ILocator? scope = null)
    {
        var root = scope ?? _page!.Locator("body");
        var locator = root.Locator(selector);

        int count;
        try
        {
            await locator.First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached, Timeout = timeoutMs });
            count = await locator.CountAsync();
        }
        catch (TimeoutException)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            var candidate = locator.Nth(i);
            try
            {
                if (!await candidate.IsVisibleAsync() || !await candidate.IsEnabledAsync())
                {
                    continue;
                }

                await candidate.ScrollIntoViewIfNeededAsync();
                await HumanDelayAsync(250, 500);
                await candidate.ClickAsync(new LocatorClickOptions { Timeout = timeoutMs });
                return true;
            }
            catch (Exception)
            {
                // sonraki adayı dene
            }
        }

        return false;
    }

    private async Task<bool> TryJsClickEasyApplyAsync()
    {
        var clicked = await _page!.EvaluateAsync<bool>(@"() => {
            const isApplyText = (text) => {
                const t = (text || '').toLowerCase().trim();
                if (!t) return false;
                if (t.includes('save') || t.includes('kaydet') || t.includes('share') || t.includes('follow')) return false;
                return t.includes('apply') || t.includes('başvur') || t.includes('basvur') ||
                       t.includes('kolay') || t.includes('আবেদন') || t.includes('easy');
            };

            const textSpans = document.querySelectorAll('span.artdeco-button__text');
            for (const span of textSpans) {
                if (!isApplyText(span.innerText)) continue;
                const btn = span.closest('button.artdeco-button, button');
                if (btn && !btn.disabled) {
                    btn.scrollIntoView({ block: 'center', inline: 'center' });
                    btn.click();
                    return true;
                }
            }

            const isApplyButton = (el) => {
                if (!el || el.disabled) return false;
                const style = window.getComputedStyle(el);
                if (style.display === 'none' || style.visibility === 'hidden') return false;
                const label = (el.getAttribute('aria-label') || '').toLowerCase();
                const cls = (el.className || '').toString().toLowerCase();
                const text = (el.innerText || '').toLowerCase();
                if (cls.includes('jobs-apply')) return true;
                if (label.includes('easy apply') || label.includes('apply to') || label.startsWith('linkedin apply')) return true;
                if (label.includes('kolay') || text.includes('easy apply')) return true;
                return false;
            };

            const nodes = document.querySelectorAll('button, a[role=""button""]');
            for (const el of nodes) {
                if (isApplyButton(el)) {
                    el.scrollIntoView({ block: 'center', inline: 'center' });
                    el.click();
                    return true;
                }
            }
            return false;
        }");

        if (clicked)
        {
            _logger.LogInformation("Easy Apply tiklandi: JavaScript");
        }

        return clicked;
    }

    private async Task<bool> TryJsClickModalPrimaryAsync(bool isSubmit)
    {
        return await _page!.EvaluateAsync<bool>(@"(isSubmit) => {
            const nodes = document.querySelectorAll('button, [role=""button""], div, span');
            for (const node of nodes) {
                const text = (node.innerText || node.textContent || '').trim().toLocaleLowerCase('tr-TR');
                const label = (node.getAttribute('aria-label') || '').trim().toLocaleLowerCase('tr-TR');
                const value = `${label} ${text}`.trim();
                if (!value || value.length > 80) continue;
                const isNext = ['ileri', 'sonraki', 'devam', 'next', 'continue', 'review', 'incele']
                    .some(term => value === term || value.includes(term));
                const isSubmitBtn = ['submit', 'gönder', 'gonder', 'başvuruyu gönder', 'basvuruyu gonder']
                    .some(term => value === term || value.includes(term));
                if ((isSubmit && !isSubmitBtn) || (!isSubmit && !isNext)) continue;

                const target = node.closest('button, [role=""button""]') || node;
                const style = window.getComputedStyle(target);
                const rect = target.getBoundingClientRect();
                if (style.display === 'none' || style.visibility === 'hidden' || rect.width === 0 || rect.height === 0) continue;
                if (target.disabled || target.getAttribute('aria-disabled') === 'true') continue;

                target.scrollIntoView({ block: 'center', inline: 'center' });
                target.click();
                return true;
            }
            return false;
        }", isSubmit);
    }

    private async Task<bool> ClickArtdecoTextButtonAsync(bool isEasyApply, bool isSubmit = false, bool isNext = false, ILocator? scope = null)
    {
        var root = scope ?? _page!.Locator("body");
        var buttons = root.Locator("button.artdeco-button").Filter(new LocatorFilterOptions
        {
            Has = root.Locator("span.artdeco-button__text")
        });

        var count = await buttons.CountAsync();
        for (var i = 0; i < count; i++)
        {
            var button = buttons.Nth(i);
            var text = (await button.Locator("span.artdeco-button__text").InnerTextAsync()).Trim();

            if (isEasyApply && IsEasyApplyText(text) && await TryClickAsync(button, 2000))
            {
                _logger.LogInformation("Easy Apply tiklandi: artdeco-button__text -> {Text}", text);
                return true;
            }

            if (isSubmit && IsSubmitText(text) && await TryClickAsync(button, 2000))
            {
                return true;
            }

            if (isNext && IsNextText(text) && await TryClickAsync(button, 2000))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsEasyApplyText(string text)
    {
        var t = text.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(t))
        {
            return false;
        }

        if (t.Contains("save") || t.Contains("kaydet") || t.Contains("share") || t.Contains("follow"))
        {
            return false;
        }

        return t.Contains("apply") || t.Contains("başvur") || t.Contains("basvur") ||
               t.Contains("kolay") || t.Contains("easy") || t.Contains("আবেদন");
    }

    private static bool IsSubmitText(string text)
    {
        var t = text.ToLowerInvariant();
        return t.Contains("submit") || t.Contains("gönder") || t.Contains("gonder") ||
               t.Contains("başvuruyu") || t.Contains("basvuruyu");
    }

    private static bool IsNextText(string text)
    {
        var t = text.ToLowerInvariant();
        return t.Contains("next") || t.Contains("review") || t.Contains("continue") ||
               t.Contains("ileri") || t.Contains("sonraki") || t.Contains("incele") ||
               t.Contains("devam");
    }

    private async Task<bool> IsSubmitReadyAsync()
    {
        var submitText = _page!.GetByText(
            new Regex("^(Başvuruyu gönder|Gönder|Submit application|Submit)$", RegexOptions.IgnoreCase));
        var submitCount = await submitText.CountAsync();
        for (var i = submitCount - 1; i >= 0; i--)
        {
            var text = submitText.Nth(i);
            if (!await text.IsVisibleAsync())
            {
                continue;
            }

            var clickable = text.Locator(
                "xpath=ancestor-or-self::*[self::button or @role='button'][1]");
            if (await clickable.CountAsync() > 0 &&
                await clickable.IsEnabledAsync() &&
                await clickable.GetAttributeAsync("aria-disabled") != "true")
            {
                return true;
            }
        }

        var buttons = _page!.Locator("button, [role='button']");
        var count = await buttons.CountAsync();
        for (var i = 0; i < count; i++)
        {
            var button = buttons.Nth(i);
            if (await button.IsVisibleAsync() && await button.IsEnabledAsync() &&
                IsSubmitText(await button.InnerTextAsync()))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<bool> ClickModalButtonByTextAsync(Func<string, bool> matches)
    {
        var buttons = _page!.Locator("button, [role='button']");
        var count = await buttons.CountAsync();
        for (var i = 0; i < count; i++)
        {
            var button = buttons.Nth(i);
            if (!await button.IsVisibleAsync() || !await button.IsEnabledAsync())
            {
                continue;
            }

            var text = (await button.InnerTextAsync()).Trim();
            if (matches(text) && await TryClickAsync(button, 2000))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<bool> TryClickAsync(ILocator locator, float timeoutMs)
    {
        try
        {
            await locator.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = timeoutMs
            });
            await locator.ScrollIntoViewIfNeededAsync();
            await HumanDelayAsync(300, 600);
            await locator.ClickAsync(new LocatorClickOptions { Force = true, Timeout = timeoutMs });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task SaveDebugScreenshotAsync(string jobId, string tag)
    {
        try
        {
            var dir = Path.Combine(Path.GetDirectoryName(_browserDataPath) ?? _browserDataPath, "logs", "screenshots");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"{tag}-{jobId}-{DateTime.Now:HHmmss}.png");
            await _page!.ScreenshotAsync(new PageScreenshotOptions { Path = path, FullPage = true });
            _logger.LogWarning("Debug screenshot: {Path}", path);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Screenshot alinamadi");
        }
    }

    private async Task<bool> ClickModalSubmitAsync()
    {
        var modal = ModalScope();

        if (await ClickModalButtonByTextAsync(IsSubmitText))
        {
            return true;
        }

        if (await ClickArtdecoTextButtonAsync(isEasyApply: false, isSubmit: true, scope: modal))
        {
            return true;
        }
        string[] selectors =
        [
            "button[aria-label='Submit application']",
            "button[aria-label*='Submit application']",
            "button[data-live-test-easy-apply-submit-button]",
            "button[aria-label*='Submit']",
            "button[aria-label*='Gönder']",
            "button[aria-label*='Başvuruyu gönder']",
            "footer button.artdeco-button--primary"
        ];

        foreach (var selector in selectors)
        {
            var button = modal.Locator(selector).Last;
            if (await TryClickAsync(button, 2000))
            {
                var text = await button.InnerTextAsync();
                if (IsNextButtonText(text))
                {
                    continue;
                }

                return true;
            }
        }

        return false;
    }

    private async Task<bool> WaitForSubmissionConfirmationAsync()
    {
        for (var attempt = 0; attempt < 15; attempt++)
        {
            await Task.Delay(1000);
            var bodyText = (await _page!.Locator("body").InnerTextAsync()).ToLowerInvariant();
            if (bodyText.Contains("başvurunuz gönderildi") ||
                bodyText.Contains("başvurunuz iletildi") ||
                bodyText.Contains("application submitted") ||
                bodyText.Contains("application was sent"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNextButtonText(string text)
    {
        return text.Contains("Next", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Review", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Sonraki", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("İleri", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> ClickModalNextAsync()
    {
        var modal = ModalScope();

        if (await _page!.Locator("[role='progressbar']").CountAsync() > 0)
        {
            var nextText = _page.GetByText(
                new Regex("^(İleri|Sonraki|Devam|İncele|Next|Continue|Review)$", RegexOptions.IgnoreCase));
            var count = await nextText.CountAsync();
            for (var i = count - 1; i >= 0; i--)
            {
                var candidate = nextText.Nth(i);
                if (!await candidate.IsVisibleAsync())
                {
                    continue;
                }

                try
                {
                    await candidate.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 3000 });
                    await HumanDelayAsync(1200, 1800);
                    return true;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "SDUI sonraki düğmesi tıklanamadı");
                }
            }

            return await TryJsClickModalPrimaryAsync(isSubmit: false);
        }

        if (await ClickModalButtonByTextAsync(IsNextText))
        {
            return true;
        }

        if (await ClickArtdecoTextButtonAsync(isEasyApply: false, isNext: true, scope: modal))
        {
            return true;
        }
        string[] selectors =
        [
            "button[aria-label='Continue to next step']",
            "button[aria-label='Review your application']",
            "button[aria-label*='Continue']",
            "button[aria-label*='Review']",
            "button[data-easy-apply-next-button]",
            "footer button.artdeco-button--primary"
        ];

        foreach (var selector in selectors)
        {
            var button = modal.Locator(selector).Last;
            if (await TryClickAsync(button, 2000))
            {
                return true;
            }
        }

        return false;
    }

    private static string WithLocale(string url, string locale)
    {
        if (string.IsNullOrWhiteSpace(locale) || url.Contains("locale=", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        return url.Contains('?') ? $"{url}&locale={locale}" : $"{url}?locale={locale}";
    }

    private async Task HumanDelayAsync(int minMs, int maxMs)
    {
        await Task.Delay(_random.Next(minMs, maxMs));
    }

    public async ValueTask DisposeAsync()
    {
        if (_context is not null)
        {
            await _context.CloseAsync();
        }

        _playwright?.Dispose();
    }

    private sealed class ScrapedJob
    {
        public string? Id { get; set; }
        public string? Title { get; set; }
        public string? Company { get; set; }
        public string? Url { get; set; }
        public string? Description { get; set; }
    }
}
