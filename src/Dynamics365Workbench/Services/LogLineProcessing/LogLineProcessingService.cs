using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace Dynamics365Workbench.Services.LogLineProcessing;

public class LogLineProcessingService : ILogLineProcessingService
{
    private static readonly Regex HttpUrlRegex = new(@"(https?://[^\s<>""]+)", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly string[] ErrorLineTokens =
    [
        "error:",
        " error ",
        "exception",
        "fatal",
        "denied",
        "cannot ",
        "can't ",
        "unable to",
        "unhandled",
        "terminating",
        "failed",
        "failure"
    ];

    private static readonly string[] SuccessLineTokens =
    [
        "successfully",
        "completed successfully",
        "succeeded",
        "operation completed",
        "push ",
        "pushed",
        "committed",
        "commit:",
        "nothing to commit",
        "already up to date",
        "fast-forward",
        "branch set up to track"
    ];

    public LogLineKind ClassifyLogLine(string line, bool overallSuccess)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0)
        {
            return LogLineKind.Neutral;
        }

        if (LooksLikeErrorLine(trimmed))
        {
            return LogLineKind.Error;
        }

        if (LooksLikeSuccessLine(trimmed))
        {
            return LogLineKind.Success;
        }

        if (overallSuccess && LooksLikeSuccessLineWhenRunOk(trimmed))
        {
            return LogLineKind.Success;
        }

        return LogLineKind.Neutral;
    }

    public string GetLogLineClass(string line, bool overallSuccess)
    {
        return ClassifyLogLine(line, overallSuccess) switch
        {
            LogLineKind.Success => "log-line log-line--success",
            LogLineKind.Error => "log-line log-line--error",
            _ => "log-line log-line--neutral"
        };
    }

    public MarkupString FormatLogLineWithLinks(string line)
    {
        if (string.IsNullOrEmpty(line))
        {
            return new MarkupString("&nbsp;");
        }

        var matches = HttpUrlRegex.Matches(line);
        if (matches.Count == 0)
        {
            return new MarkupString(WebUtility.HtmlEncode(line));
        }

        var sb = new StringBuilder();
        var lastIndex = 0;
        foreach (Match match in matches)
        {
            if (match.Index > lastIndex)
            {
                sb.Append(WebUtility.HtmlEncode(line[lastIndex..match.Index]));
            }

            var raw = match.Value;
            var url = TrimUrlTrailingJunk(raw);
            var safeHref = WebUtility.HtmlEncode(url);
            var linkLabel = WebUtility.HtmlEncode(url);
            sb.Append("<a href=\"")
                .Append(safeHref)
                .Append("\" target=\"_blank\" rel=\"noopener noreferrer\" class=\"log-link\">")
                .Append(linkLabel)
                .Append("</a>");

            // Punctuation trimmed off the end of the URL (a full stop, closing bracket and so on) still belongs to the line.
            lastIndex = match.Index + url.Length;
        }

        if (lastIndex < line.Length)
        {
            sb.Append(WebUtility.HtmlEncode(line[lastIndex..]));
        }

        return new MarkupString(sb.ToString());
    }

    private static bool LooksLikeErrorLine(string line)
    {
        foreach (var token in ErrorLineTokens)
        {
            if (line.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LooksLikeSuccessLine(string line)
    {
        if (line.StartsWith("Branch used:", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("Solution unpacked to:", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (line.StartsWith("Switched to a new branch", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("Switched to branch", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (line.StartsWith("To https://", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("To http://", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (line.Contains("[new branch]", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var token in SuccessLineTokens)
        {
            if (line.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LooksLikeSuccessLineWhenRunOk(string line)
    {
        if (line.StartsWith("git ", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("Checking out", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("Unpacking", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("Writing", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var trimmedStart = line.TrimStart();
        if (trimmedStart.StartsWith('*') &&
            trimmedStart.Contains("branch", StringComparison.OrdinalIgnoreCase) &&
            trimmedStart.Contains("->", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (line.Contains("https://", StringComparison.OrdinalIgnoreCase) &&
            !LooksLikeErrorLine(line))
        {
            return true;
        }

        return line.Contains("done", StringComparison.OrdinalIgnoreCase) &&
               !LooksLikeErrorLine(line);
    }

    private static string TrimUrlTrailingJunk(string url)
    {
        while (url.Length > 0)
        {
            var c = url[^1];
            if (c is '.' or ',' or ';' or ')' or ']' or '\'' or '"')
            {
                url = url[..^1];
            }
            else
            {
                break;
            }
        }

        return url;
    }
}
