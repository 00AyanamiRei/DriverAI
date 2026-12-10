using DriverAI.Core.Models;
using DriverAI.Core.Services.Ai;
using Xunit;

namespace DriverAI.Tests;

public sealed class AiChatClientManagerTests : IDisposable
{
    private readonly AiChatClientManager _sut = new();

    [Fact]
    public async Task GetOrCreateClientAsync_SameOllamaSettings_ReturnsCachedInstance()
    {
        var settings = new AiSettings
        {
            Provider = AiProvider.Ollama,
            OllamaEndpoint = "http://localhost:11434",
            OllamaModel = "llama3"
        };

        var client1 = await _sut.GetOrCreateClientAsync(settings);
        var client2 = await _sut.GetOrCreateClientAsync(settings);

        Assert.Same(client1, client2);
        Assert.Equal(settings, _sut.CurrentSettings);
    }

    [Fact]
    public async Task GetOrCreateClientAsync_DifferentSettings_RebuildsClient()
    {
        var settings1 = new AiSettings { Provider = AiProvider.Ollama, OllamaModel = "llama3" };
        var settings2 = new AiSettings { Provider = AiProvider.Ollama, OllamaModel = "mistral" };

        var client1 = await _sut.GetOrCreateClientAsync(settings1);
        var client2 = await _sut.GetOrCreateClientAsync(settings2);

        Assert.NotSame(client1, client2);
        Assert.Equal(settings2, _sut.CurrentSettings);
    }

    [Fact]
    public async Task RestartEngineAsync_SameSettings_RebuildsClient()
    {
        var settings = new AiSettings { Provider = AiProvider.Ollama, OllamaModel = "llama3" };

        var client1 = await _sut.GetOrCreateClientAsync(settings);
        var client2 = await _sut.RestartEngineAsync(settings);

        Assert.NotSame(client1, client2);
    }

    [Fact]
    public async Task GetOrCreateClientAsync_InvalidProvider_ThrowsArgumentOutOfRangeException()
    {
        var settings = new AiSettings { Provider = (AiProvider)999 };

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _sut.GetOrCreateClientAsync(settings));
    }

    public void Dispose() => _sut.Dispose();
}