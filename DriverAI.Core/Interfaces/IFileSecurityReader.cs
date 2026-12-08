namespace DriverAI.Core.Interfaces;

public interface IFileSecurityReader
{
    bool Exists(string path);
    bool IsReparsePoint(string path);
    string GetFullPath(string path);
}