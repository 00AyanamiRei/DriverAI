using DriverAI.Core.Interfaces;

namespace DriverAI.Core.Security;

public sealed record SecurityValidationResult(bool IsValid, string? FailureReason = null);

public sealed class PathSecurityValidator
{
    private const string SystemSid = "S-1-5-18";
    private const string AdministratorsSid = "S-1-5-32-544";
    private const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    private static readonly HashSet<string> AllowedWriteSids = new(StringComparer.OrdinalIgnoreCase)
    {
        SystemSid,
        AdministratorsSid,
        TrustedInstallerSid
    };

    private static readonly HashSet<string> AllowedOwnerSids = new(StringComparer.OrdinalIgnoreCase)
    {
        SystemSid,
        AdministratorsSid
    };

    private readonly IFileSecurityReader _fileReader;

    public PathSecurityValidator(IFileSecurityReader fileReader)
    {
        _fileReader = fileReader;
    }

    public bool IsPathSafe(string targetPath, string allowedRoot)
    {
        return ValidatePathStructure(targetPath, allowedRoot).IsValid;
    }

    /// <summary>
    /// Повна перевірка захищеного каталогу (шлях, reparse points, GetFinalPath, власник та DACL).
    /// </summary>
    public SecurityValidationResult ValidateSecureDirectory(string targetPath, string? allowedRoot = null)
    {
        var structureResult = ValidatePathStructure(targetPath, allowedRoot);
        if (!structureResult.IsValid)
            return structureResult;

        var fullTarget = _fileReader.GetFullPath(targetPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (!_fileReader.Exists(fullTarget))
            return new SecurityValidationResult(false, "Target directory does not exist.");

        // 1. Перевірка GetFinalPathNameByHandle (відсутність прихованих junction/symlink)
        var finalPath = _fileReader.GetFinalPath(fullTarget)?
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.IsNullOrEmpty(finalPath) ||
            !finalPath.Equals(fullTarget, StringComparison.OrdinalIgnoreCase))
        {
            return new SecurityValidationResult(false, "Final path does not match target path (possible symlink or junction).");
        }

        // 2. Перевірка власника (SYSTEM або Administrators)
        var ownerSid = _fileReader.GetOwnerSid(fullTarget);
        if (string.IsNullOrEmpty(ownerSid) || !AllowedOwnerSids.Contains(ownerSid))
        {
            return new SecurityValidationResult(false, $"Untrusted directory owner SID: {ownerSid ?? "unknown"}.");
        }

        // 3. Перевірка DACL (запис дозволено лише SYSTEM, Administrators, TrustedInstaller)
        var rules = _fileReader.GetAccessRules(fullTarget);
        foreach (var rule in rules)
        {
            if (rule.IsAllow && rule.HasWriteOrModifyRights && !AllowedWriteSids.Contains(rule.IdentitySid))
            {
                return new SecurityValidationResult(false, $"Insecure DACL: write access granted to {rule.IdentitySid}.");
            }
        }

        return new SecurityValidationResult(true);
    }

    private SecurityValidationResult ValidatePathStructure(string targetPath, string? allowedRoot)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            return new SecurityValidationResult(false, "Target path is empty.");

        string fullTarget;
        try
        {
            fullTarget = _fileReader.GetFullPath(targetPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return new SecurityValidationResult(false, "Invalid target path format.");
        }

        string? fullRoot = null;
        if (!string.IsNullOrWhiteSpace(allowedRoot))
        {
            try
            {
                fullRoot = _fileReader.GetFullPath(allowedRoot)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return new SecurityValidationResult(false, "Invalid root path format.");
            }

            var rootWithSlash = fullRoot + Path.DirectorySeparatorChar;
            if (!fullTarget.Equals(fullRoot, StringComparison.OrdinalIgnoreCase) &&
                !fullTarget.StartsWith(rootWithSlash, StringComparison.OrdinalIgnoreCase))
            {
                return new SecurityValidationResult(false, "Target path is outside the allowed root directory.");
            }
        }
        else if (allowedRoot is not null)
        {
            return new SecurityValidationResult(false, "Allowed root path is empty.");
        }

        // Перевірка кожного сегмента шляху на ReparsePoint
        var current = fullTarget;
        while (!string.IsNullOrEmpty(current))
        {
            if (_fileReader.Exists(current) && _fileReader.IsReparsePoint(current))
                return new SecurityValidationResult(false, $"Reparse point detected at: {current}");

            if (fullRoot is not null && current.Equals(fullRoot, StringComparison.OrdinalIgnoreCase))
                break;

            var parent = Path.GetDirectoryName(current);
            if (parent is null || parent.Equals(current, StringComparison.OrdinalIgnoreCase))
                break;

            current = parent;
        }

        return new SecurityValidationResult(true);
    }
}