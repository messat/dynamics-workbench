namespace Dynamics365Workbench.Models;

public sealed class AlmAutomationOptions
{
    public const string SectionName = "AlmAutomation";

    public string RepositoryRoot { get; set; } = string.Empty;

    public string UnpackScriptPath { get; set; } = @"scripts\Unpack-And-Push.ps1";

    public string PackScriptPath { get; set; } = @"scripts\Pack-Solution.ps1";

    public string UploadsRoot { get; set; } = @"App_Data\Uploads";

    public string UnpackedRoot { get; set; } = @"App_Data\Unpacked";

    public string PowerShellExecutable { get; set; } = "powershell.exe";

    public int MaxUploadSizeMb { get; set; } = 100;
}
