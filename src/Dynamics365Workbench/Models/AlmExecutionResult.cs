namespace Dynamics365Workbench.Models;

public sealed record AlmExecutionResult(
    bool Success,
    int ExitCode,
    string ZipPath,
    string RepositoryRoot,
    string? BranchName,
    string? SolutionFolder,
    string StandardOutput,
    string StandardError);
