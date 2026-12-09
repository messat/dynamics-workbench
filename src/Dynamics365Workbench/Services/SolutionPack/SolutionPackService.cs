using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.SolutionPack;

public sealed class SolutionPackService(
    IOptions<AlmAutomationOptions> options,
    IWebHostEnvironment environment,
    ILogger<SolutionPackService> logger) : ISolutionPackService
{
    private readonly IOptions<AlmAutomationOptions> _options = options;
    private readonly IWebHostEnvironment _environment = environment;
    private readonly ILogger<SolutionPackService> _logger = logger;

    public async Task<SolutionPackResult> PackSolutionAsync(
        string solutionRelativePath,
        string packageType,
        IProgress<AlmLogLineEvent>? logProgress = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedSolutionPath = NormalizeRelativePath(solutionRelativePath);
        if (string.IsNullOrWhiteSpace(normalizedSolutionPath) || normalizedSolutionPath.Contains('/'))
        {
            throw new InvalidOperationException("Choose a top-level solution folder before packing.");
        }

        var normalizedPackageType = NormalizePackageType(packageType);
        var currentOptions = _options.Value;

        if (string.IsNullOrWhiteSpace(currentOptions.RepositoryRoot))
        {
            throw new InvalidOperationException("Set AlmAutomation:RepositoryRoot before packing a solution.");
        }

        var repositoryRoot = ResolvePath(currentOptions.RepositoryRoot, _environment.ContentRootPath);
        var solutionsRoot = Path.Combine(repositoryRoot, "solutions");
        var packScriptPath = ResolvePath(currentOptions.PackScriptPath, repositoryRoot);

        if (!Directory.Exists(repositoryRoot))
        {
            throw new DirectoryNotFoundException($"Configured ALM repo was not found: {repositoryRoot}");
        }

        if (!Directory.Exists(solutionsRoot))
        {
            throw new DirectoryNotFoundException($"Solutions folder was not found: {solutionsRoot}");
        }

        if (!File.Exists(packScriptPath))
        {
            throw new FileNotFoundException($"Pack script was not found: {packScriptPath}", packScriptPath);
        }

        var solutionFolders = new DirectoryInfo(solutionsRoot)
            .EnumerateDirectories()
            .OrderBy(directory => directory.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (solutionFolders.Length == 0)
        {
            throw new InvalidOperationException($"No solution folders were found under: {solutionsRoot}");
        }

        var selectedFolder = solutionFolders.FirstOrDefault(directory =>
            string.Equals(directory.Name, normalizedSolutionPath, StringComparison.OrdinalIgnoreCase));

        if (selectedFolder is null)
        {
            throw new DirectoryNotFoundException($"Solution folder not found under solutions: {normalizedSolutionPath}");
        }

        var solutionChoice = Array.FindIndex(solutionFolders, directory =>
            string.Equals(directory.FullName, selectedFolder.FullName, StringComparison.OrdinalIgnoreCase)) + 1;

        using var process = CreateProcess(
            currentOptions.PowerShellExecutable,
            packScriptPath,
            repositoryRoot);

        _logger.LogInformation(
            "Triggering solution pack for {SolutionFolder} with package type {PackageType}",
            selectedFolder.Name,
            normalizedPackageType);

        process.Start();

        var stdoutBuilder = new StringBuilder();
        var stderrBuilder = new StringBuilder();

        var inputTask = WriteScriptInputsAsync(
            process.StandardInput,
            solutionChoice,
            normalizedPackageType);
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

        await Task.WhenAll(inputTask, stdoutPump, stderrPump, exitTask).ConfigureAwait(false);

        var standardOutput = stdoutBuilder.ToString();
        var standardError = stderrBuilder.ToString();
        var outputZipPath = ExtractValue(standardOutput, "Packed solution created at:") ??
                            ExtractValue(standardOutput, "Output zip:");

        return new SolutionPackResult(
            process.ExitCode == 0,
            process.ExitCode,
            selectedFolder.Name,
            normalizedPackageType,
            repositoryRoot,
            packScriptPath,
            outputZipPath,
            standardOutput,
            standardError);
    }

    private static async Task WriteScriptInputsAsync(
        StreamWriter standardInput,
        int solutionChoice,
        string packageType)
    {
        await standardInput.WriteLineAsync(solutionChoice.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
        await standardInput.WriteLineAsync(packageType).ConfigureAwait(false);
        await standardInput.FlushAsync().ConfigureAwait(false);
        standardInput.Close();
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

    private static Process CreateProcess(
        string powerShellExecutable,
        string packScriptPath,
        string repositoryRoot)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = powerShellExecutable,
            RedirectStandardInput = true,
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
        startInfo.ArgumentList.Add(packScriptPath);
        startInfo.ArgumentList.Add("-RepoPath");
        startInfo.ArgumentList.Add(repositoryRoot);

        return new Process { StartInfo = startInfo };
    }

    private static string NormalizePackageType(string? packageType) =>
        packageType?.Trim() switch
        {
            "Managed" => "Managed",
            "Unmanaged" or "" or null => "Unmanaged",
            _ => throw new InvalidOperationException("Package type must be Managed or Unmanaged.")
        };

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

    private static string NormalizeRelativePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return string.Join(
            '/',
            value.Trim().Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string ResolvePath(string path, string basePath)
    {
        if (Path.IsPathRooted(path))
        {
            return path;
        }

        return Path.GetFullPath(Path.Combine(basePath, path));
    }
}
