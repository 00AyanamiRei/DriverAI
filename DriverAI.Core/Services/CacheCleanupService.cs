namespace DriverAI.Core.Services;

public sealed class CacheCleanupService
{
    public static string DefaultCacheDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DriverAI",
        "Cache");

    public int CleanExpiredCache(int retentionDays, string? cacheDirectory = null)
    {
        var dir = cacheDirectory ?? DefaultCacheDirectory;
        if (!Directory.Exists(dir) || retentionDays < 0)
            return 0;

        var cutoffUtc = DateTime.UtcNow.AddDays(-retentionDays);
        var deletedCount = 0;

        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoffUtc)
                {
                    File.Delete(file);
                    deletedCount++;
                }
            }
            catch
            {
                // Ігноруємо заблоковані або системні файли
            }
        }

        foreach (var subDir in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length))
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(subDir).Any())
                    Directory.Delete(subDir);
            }
            catch
            {
            }
        }

        return deletedCount;
    }
}