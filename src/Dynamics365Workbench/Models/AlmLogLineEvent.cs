namespace Dynamics365Workbench.Models;

/// <summary>
/// One line written by the unpack or pack script (stdout or stderr), streamed to the live log.
/// </summary>
public readonly record struct AlmLogLineEvent(string Line, bool FromErrorStream);
