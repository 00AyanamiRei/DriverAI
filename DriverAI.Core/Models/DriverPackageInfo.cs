namespace DriverAI.Core.Models;

public sealed record DriverPackageInfo(
    string PublishedName,
    string OriginalName,
    string ProviderName,
    string ClassName,
    string Version,
    string SignerName);