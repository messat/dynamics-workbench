using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Options;
using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.AlmAutomation;

public sealed class AlmAutomationService(
    IOptions<AlmAutomationOptions> options,
    IWebHostEnvironment environment,
    ILogger<AlmAutomationService> logger) : IAlmAutomationService
{
    private readonly IOptions<AlmAutomationOptions> _options = options;
    private readonly IWebHostEnvironment _environment = environment;
    private readonly ILogger<AlmAutomationService> _logger = logger;

    public async Task<AlmExecutionResult> ProcessSolutionAsync(
        IBrowserFile file,
        string? commitMessage,
        IProgress<AlmLogLineEvent>? logProgress = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(Path.GetExtension(file.Name), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only .zip files can be processed by the workbench.");
        }

        var currentOptions = _options.Value;

        if (string.IsNullOrWhiteSpace(currentOptions.RepositoryRoot))
        {
            throw new InvalidOperationException("Set AlmAutomation:RepositoryRoot before uploading a solution.");
        }

        var repositoryRoot = ResolvePath(currentOptions.RepositoryRoot, _environment.ContentRootPath);
        var unpackScriptPath = ResolveConfiguredScriptPath(
            currentOptions.UnpackScriptPath,
            repositoryRoot,
            "Set AlmAutomation:UnpackScriptPath before uploading a solution.");
        var wrapperScriptPath = GetBundledAutomationScriptPath("Invoke-AlmUnpack.ps1");
        var uploadsRoot = ResolvePath(currentOptions.UploadsRoot, _environment.ContentRootPath);

        if (!Directory.Exists(repositoryRoot))
        {
            throw new DirectoryNotFoundException($"Configured ALM repo was not found: {repositoryRoot}");
        }

        if (!File.Exists(unpackScriptPath))
        {
            throw new FileNotFoundException($"Unpack script was not found: {unpackScriptPath}", unpackScriptPath);
        }

        Directory.CreateDirectory(uploadsRoot);

        var savedZipPath = await SaveBrowserUploadAsync(file, uploadsRoot, currentOptions.MaxUploadSizeMb, cancellationToken);
        var resolvedCommitMessage = BuildCommitMessage(file.Name, commitMessage);

        using var process = CreateRepoUnpackProcess(
            currentOptions.PowerShellExecutable,
            wrapperScriptPath,
            savedZipPath,
            repositoryRoot,
            unpackScriptPath,
            resolvedCommitMessage);

        _logger.LogInformation(
            "Triggering ALM unpack for {FileName} against repo {RepositoryRoot}",
            file.Name,
            repositoryRoot);

        return await RunProcessAsync(process, savedZipPath, repositoryRoot, logProgress, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<AlmExecutionResult> RunProcessAsync(
        Process process,
        string savedZipPath,
        string repositoryRoot,
        IProgress<AlmLogLineEvent>? logProgress,
        CancellationToken cancellationToken)
    {
        process.Start();

        var stdoutBuilder = new StringBuilder();
        var stderrBuilder = new StringBuilder();

        var stdoutPump = PumpStreamLinesAsync(
            process.StandardOutput,
            stdoutBuilder,
            fromErrorStream: false,
            logProgress,
            cancellationToken);
        var stderrPump = PumpStreamLinesAsync(
            process.StandardError,
            stderrBuilder,
            fromErrorStream: true,
            logProgress,
            cancellationToken);
        var exitTask = process.WaitForExitAsync(cancellationToken);

        await Task.WhenAll(stdoutPump, stderrPump, exitTask).ConfigureAwait(false);

        var standardOutput = stdoutBuilder.ToString();
        var standardError = stderrBuilder.ToString();
        var branchUsed = ExtractValue(standardOutput, "Branch used:");
        var solutionFolder = ExtractValue(standardOutput, "Solution unpacked to:");

        return new AlmExecutionResult(
            process.ExitCode == 0,
            process.ExitCode,
            savedZipPath,
            repositoryRoot,
            branchUsed,
            solutionFolder,
            standardOutput,
            standardError);
    }

    private static async Task PumpStreamLinesAsync(
        StreamReader reader,
        StringBuilder accumulator,
        bool fromErrorStream,
        IProgress<AlmLogLineEvent>? logProgress,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            accumulator.AppendLine(line);
            logProgress?.Report(new AlmLogLineEvent(line, fromErrorStream));
        }
    }

    private static Process CreateRepoUnpackProcess(
        string powerShellExecutable,
        string wrapperScriptPath,
        string zipPath,
        string repositoryRoot,
        string unpackScriptPath,
        string commitMessage)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = powerShellExecutable,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = repositoryRoot
        };

        startInfo.ArgumentList.Add("-NoLogo");
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(wrapperScriptPath);
        startInfo.ArgumentList.Add("-SourceZipPath");
        startInfo.ArgumentList.Add(zipPath);
        startInfo.ArgumentList.Add("-AlmRepoPath");
        startInfo.ArgumentList.Add(repositoryRoot);
        startInfo.ArgumentList.Add("-ExternalScriptPath");
        startInfo.ArgumentList.Add(unpackScriptPath);
        startInfo.ArgumentList.Add("-CommitMessage");
        startInfo.ArgumentList.Add(commitMessage);

        return new Process { StartInfo = startInfo };
    }

    private async Task<string> SaveBrowserUploadAsync(
        IBrowserFile file,
        string uploadsRoot,
        int maxUploadSizeMb,
        CancellationToken cancellationToken)
    {
        var maxUploadBytes = Math.Max(1, maxUploadSizeMb) * 1024L * 1024L;

        if (file.Size > maxUploadBytes)
        {
            throw new InvalidOperationException(
                $"The uploaded file exceeds the configured {maxUploadSizeMb} MB limit.");
        }

        var savedFileName = SanitizeFileName(Path.GetFileName(file.Name));
        var savedZipPath = Path.Combine(uploadsRoot, savedFileName);

        await using var sourceStream = file.OpenReadStream(maxUploadBytes, cancellationToken);
        await using var destinationStream = File.Create(savedZipPath);
        await sourceStream.CopyToAsync(destinationStream, cancellationToken);

        return savedZipPath;
    }

    private string GetBundledAutomationScriptPath(string scriptFileName)
    {
        var scriptPath = Path.Combine(_environment.ContentRootPath, "Automation", scriptFileName);
        if (!File.Exists(scriptPath))
        {
            throw new FileNotFoundException($"Wrapper script was not found: {scriptPath}", scriptPath);
        }

        return scriptPath;
    }

    private static string ResolveConfiguredScriptPath(
        string configuredPath,
        string basePath,
        string missingConfigurationMessage)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            throw new InvalidOperationException(missingConfigurationMessage);
        }

        return ResolvePath(configuredPath, basePath);
    }

    private static string BuildCommitMessage(string fileName, string? commitMessage)
    {
        if (!string.IsNullOrWhiteSpace(commitMessage))
        {
            return commitMessage.Trim();
        }

        var solutionName = Path.GetFileNameWithoutExtension(fileName);
        return $"Updated unpacked Power Platform solution for {solutionName}";
    }

    private static string? ExtractValue(string text, string prefix)
    {
        foreach (var rawLine in text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return line[prefix.Length..].Trim();
            }
        }

        return null;
    }

    private static string ResolvePath(string path, string basePath)
    {
        if (Path.IsPathRooted(path))
        {
            return path;
        }

        return Path.GetFullPath(Path.Combine(basePath, path));
    }

    private static string SanitizeFileName(string value)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        return string.Concat(value.Select(character => invalidCharacters.Contains(character) ? '-' : character));
    }
}
