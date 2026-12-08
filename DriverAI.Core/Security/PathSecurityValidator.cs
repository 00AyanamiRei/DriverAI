using DriverAI.Core.Interfaces;

namespace DriverAI.Core.Security;

public sealed class PathSecurityValidator
{
    private readonly IFileSecurityReader _fileReader;

    public PathSecurityValidator(IFileSecurityReader fileReader)
    {
        _fileReader = fileReader;
    }

    /// <summary>
    /// Перевіряє, чи шлях безпечний, знаходиться в межах allowedRoot і не містить symlink/junction.
    /// </summary>
    public bool IsPathSafe(string targetPath, string allowedRoot)
    {
        if (string.IsNullOrWhiteSpace(targetPath) || string.IsNullOrWhiteSpace(allowedRoot))
            return false;

        string fullTarget;
        string fullRoot;

        try
        {
            fullTarget = _fileReader.GetFullPath(targetPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            fullRoot = _fileReader.GetFullPath(allowedRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return false;
        }

        // 1. Перевірка, що шлях знаходиться всередині дозволеної директорії
        var rootWithSlash = fullRoot + Path.DirectorySeparatorChar;
        if (!fullTarget.Equals(fullRoot, StringComparison.OrdinalIgnoreCase) &&
            !fullTarget.StartsWith(rootWithSlash, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // 2. Перевірка кожного сегмента шляху на ReparsePoint (symlink / junction)
        var current = fullTarget;
        while (!string.IsNullOrEmpty(current))
        {
            if (_fileReader.Exists(current) && _fileReader.IsReparsePoint(current))
                return false;

            if (current.Equals(fullRoot, StringComparison.OrdinalIgnoreCase))
                break;

            var parent = Path.GetDirectoryName(current);
            if (parent is null || parent.Equals(current, StringComparison.OrdinalIgnoreCase))
                break;

            current = parent;
        }

        return true;
    }
}