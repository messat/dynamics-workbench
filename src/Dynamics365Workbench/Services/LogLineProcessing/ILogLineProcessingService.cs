using Microsoft.AspNetCore.Components;

namespace Dynamics365Workbench.Services.LogLineProcessing;

/// <summary>
/// Processes and classifies PowerShell execution log lines for display.
/// Handles classification (error/success/neutral), formatting, and link extraction.
/// </summary>
public interface ILogLineProcessingService
{
    /// <summary>
    /// Classifies a log line as error, success, or neutral based on keyword detection.
    /// </summary>
    LogLineKind ClassifyLogLine(string line, bool overallSuccess);

    /// <summary>
    /// Returns the CSS class name for styling a log line based on its content.
    /// </summary>
    string GetLogLineClass(string line, bool overallSuccess);

    /// <summary>
    /// Formats a log line for HTML display, converting URLs to clickable links.
    /// </summary>
    MarkupString FormatLogLineWithLinks(string line);
}

public enum LogLineKind
{
    Neutral,
    Success,
    Error
}
