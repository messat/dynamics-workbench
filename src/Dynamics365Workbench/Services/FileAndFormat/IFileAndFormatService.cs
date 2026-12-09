namespace Dynamics365Workbench.Services.FileAndFormat;

/// <summary>
/// Handles file validation and formatting utilities.
/// </summary>
public interface IFileAndFormatService
{
    /// <summary>
    /// Determines if a filename represents a valid .zip archive.
    /// </summary>
    bool IsZipFileName(string fileName);

    /// <summary>
    /// Formats a byte size into a human-readable string (KB or MB).
    /// </summary>
    string FormatFileSize(long bytes);
}
