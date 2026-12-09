namespace Dynamics365Workbench.Services.FileAndFormat;

public class FileAndFormatService : IFileAndFormatService
{
    public bool IsZipFileName(string fileName) =>
        string.Equals(Path.GetExtension(fileName), ".zip", StringComparison.OrdinalIgnoreCase);

    public string FormatFileSize(long bytes)
    {
        const double kilobyte = 1024;
        const double megabyte = kilobyte * 1024;

        return bytes >= megabyte
            ? $"{bytes / megabyte:0.0} MB"
            : $"{bytes / kilobyte:0.0} KB";
    }
}
