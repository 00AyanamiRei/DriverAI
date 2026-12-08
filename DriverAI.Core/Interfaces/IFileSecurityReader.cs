namespace DriverAI.Core.Interfaces;

public sealed record FileAccessRuleInfo(
    string IdentitySid,
    bool IsAllow,
    bool HasWriteOrModifyRights);

public interface IFileSecurityReader
{
    bool Exists(string path);
    bool IsReparsePoint(string path);
    string GetFullPath(string path);
    string? GetFinalPath(string path);
    string? GetOwnerSid(string path);
    IReadOnlyList<FileAccessRuleInfo> GetAccessRules(string path);
}
