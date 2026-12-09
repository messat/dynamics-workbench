using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using Dynamics365Workbench.Components;
using Dynamics365Workbench.Data;
using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.Audit;
using Dynamics365Workbench.Services.ConfigurationValidation;
using Dynamics365Workbench.Services.ExportSolutionState;
using Dynamics365Workbench.Services.LogLineProcessing;
using Dynamics365Workbench.Services.FileAndFormat;
using Dynamics365Workbench.Services.SolutionExplorerNavigation;
using Dynamics365Workbench.Services.TenantSolutions;
using Dynamics365Workbench.Services.SolutionExplorer;
using Dynamics365Workbench.Services.AlmAutomation;
using Dynamics365Workbench.Services.PowerPlatform;
using Dynamics365Workbench.Services.SolutionPack;
using MudBlazor.Services;
using Microsoft.Identity.Web;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.Configure<AlmAutomationOptions>(
    builder.Configuration.GetSection(AlmAutomationOptions.SectionName));
builder.Services.Configure<PowerPlatformOptions>(
    builder.Configuration.GetSection(PowerPlatformOptions.SectionName));
builder.Services.AddHttpClient();
builder.Services.AddHttpContextAccessor();

builder.Services.AddDbContext<AuditDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("AuditDb")));
builder.Services.AddScoped<IAuditService, AuditService>();

builder.Services
    .AddAuthentication("OpenIdConnect")
    .AddMicrosoftIdentityWebApp(options =>
    {
        builder.Configuration.Bind("AzureAd", options);
        options.ResponseType = "code";
    });

builder.Services.AddAuthorization();

// Runs the ALM repo's Unpack-And-Push.ps1
builder.Services.AddScoped<IAlmAutomationService, AlmAutomationService>();

// Export solution workflow on the home page
builder.Services.AddScoped<IExportSolutionStateService, ExportSolutionStateService>();
builder.Services.AddScoped<IConfigurationValidationService, ConfigurationValidationService>();

// Log line processing and formatting services
builder.Services.AddSingleton<ILogLineProcessingService, LogLineProcessingService>();
builder.Services.AddSingleton<IFileAndFormatService, FileAndFormatService>();
builder.Services.AddScoped<ISolutionExplorerNavigationService, SolutionExplorerNavigationService>();

// Dataverse calls, Solution Explorer and packing
builder.Services.AddScoped<IPowerPlatformSolutionService, PowerPlatformSolutionService>();
builder.Services.AddScoped<ISolutionExplorerCoreService, SolutionExplorerService>();
builder.Services.AddScoped<ISolutionPackService, SolutionPackService>();

// Page-specific state services
builder.Services.AddScoped<ITenantSolutionsStateService, TenantSolutionsStateService>();
builder.Services.AddScoped<ISolutionExplorerStateService, SolutionExplorerStateService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.Use(async (context, next) =>
{
    await next();

    if (context.Response.StatusCode == StatusCodes.Status404NotFound &&
        HttpMethods.IsGet(context.Request.Method) &&
        !Path.HasExtension(context.Request.Path) &&
        !context.Request.Path.StartsWithSegments("/error"))
    {
        context.Response.Clear();
        context.Response.Redirect("/error");
    }
});

app.MapGet("/api/auth/logout", async (HttpContext context) =>
{
    await context.SignOutAsync("Cookies");
    await context.SignOutAsync("OpenIdConnect");
});

app.MapGet(
    "/api/power-platform/solutions/export",
    async (
        string solutionName,
        string? solutionVersion,
        string? environmentUrl,
        [FromServices] IPowerPlatformSolutionService solutionService,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var export = await solutionService.ExportUnmanagedSolutionAsync(
                solutionName,
                solutionVersion,
                environmentUrl,
                cancellationToken);

            return Results.File(export.Content, "application/zip", export.FileName);
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    });

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .RequireAuthorization();

app.Run();
