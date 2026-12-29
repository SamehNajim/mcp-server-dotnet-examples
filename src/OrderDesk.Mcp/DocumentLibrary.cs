namespace OrderDesk.Mcp;

public sealed class DocumentLibrary(string root)
{
    private readonly string _root = Path.GetFullPath(root);

    /// <summary>
    /// Looks the name up in the folder's own listing. The caller's text never becomes part of a path, so
    /// "..", absolute paths and alternate separators have nothing to act on.
    /// </summary>
    public string? Read(string name)
    {
        var file = Directory.EnumerateFiles(_root, "*.md")
            .FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase));
        return file is null ? null : File.ReadAllText(file);
    }

    public IReadOnlyList<string> Names() =>
        [.. Directory.EnumerateFiles(_root, "*.md").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal)];
}
