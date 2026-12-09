namespace Dynamics365Workbench.Tests.TestSupport;

/// <summary>
/// A throwaway folder under the system temp path, deleted when the test finishes.
/// </summary>
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "Dynamics365Workbench.Tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>Writes a file at a path relative to this folder, creating any parent folders.</summary>
    public string WriteFile(string relativePath, string content)
    {
        var fullPath = Combine(relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        return fullPath;
    }

    /// <summary>Creates a folder at a path relative to this folder.</summary>
    public string CreateFolder(string relativePath)
    {
        var fullPath = Combine(relativePath);
        Directory.CreateDirectory(fullPath);
        return fullPath;
    }

    public string Combine(string relativePath) =>
        System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (IOException)
        {
            // A process started by a test can briefly hold a file open. The OS temp cleanup will remove it later.
        }
    }
}
