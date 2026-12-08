using DriverAI.Core.Interfaces;

namespace DriverAI.Core.Security;

public sealed class WindowsFileSecurityReader : IFileSecurityReader
{
    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public bool IsReparsePoint(string path)
    {
        if (!Exists(path))
            return false;

        var attributes = File.GetAttributes(path);
        return (attributes & FileAttributes.ReparsePoint) != 0;
    }

    public string GetFullPath(string path) => Path.GetFullPath(path);
}