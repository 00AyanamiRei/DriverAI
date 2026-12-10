using DriverAI.Core.Ipc;
using Xunit;

namespace DriverAI.Tests;

public sealed class ElevatedIpcClientTests
{
    [Fact]
    public void IsConnected_NewClient_ReturnsFalse()
    {
        var client = new ElevatedIpcClient("nonexistent.exe");
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task ConnectAsync_MissingExecutable_ThrowsFileNotFoundException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.exe");
        await using var client = new ElevatedIpcClient(missingPath);

        await Assert.ThrowsAsync<FileNotFoundException>(() => client.ConnectAsync());
    }

    [Fact]
    public async Task SendAsync_WhenNotConnected_ThrowsInvalidOperationException()
    {
        await using var client = new ElevatedIpcClient("dummy.exe");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.SendAsync(ElevatedCommandType.Ping));
    }

    [Fact]
    public async Task HandshakeAsync_WhenNotConnected_ThrowsInvalidOperationException()
    {
        await using var client = new ElevatedIpcClient("dummy.exe");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.HandshakeAsync());
    }

    [Fact]
    public async Task DisposeAsync_WhenNotConnected_CompletesWithoutException()
    {
        var client = new ElevatedIpcClient("dummy.exe");
        await client.DisposeAsync();
        Assert.False(client.IsConnected);
    }
}