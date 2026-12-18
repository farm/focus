namespace Tabnesia.Tests;

/// <summary>A folder of its own for one test, standing in for the app's data folder; gone afterwards.</summary>
sealed class TempFolder : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("tabnesia-test-").FullName;

    public string At(params string[] parts) => Path.Combine([Root, .. parts]);

    public string Write(string relative, string text = "x")
    {
        var path = At(relative.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    public bool Has(string relative) => Path.Exists(At(relative.Split('/')));

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
