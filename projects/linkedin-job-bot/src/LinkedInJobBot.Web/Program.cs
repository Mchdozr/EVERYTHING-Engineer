using LinkedInJobBot.Core;
using LinkedInJobBot.Core.Configuration;
using LinkedInJobBot.Core.Services;
using LinkedInJobBot.LinkedIn;
using LinkedInJobBot.Web.Components;
using LinkedInJobBot.Web.Services;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);
var contentRoot = builder.Environment.ContentRootPath;

builder.Services.Configure<JobBotOptions>(builder.Configuration.GetSection(JobBotOptions.SectionName));
builder.Services.AddJobBotCore(contentRoot);
builder.Services.AddLinkedInAutomation();
builder.Services.AddSingleton<RunStateService>();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
