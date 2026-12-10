using DriverAI.Core.Models;
using Microsoft.Extensions.AI;
using OllamaSharp;

namespace DriverAI.Core.Services.Ai;

public sealed class AiChatClientManager : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChatClient? _currentClient;
    private AiSettings _currentSettings = new();

    public AiSettings CurrentSettings => _currentSettings;

    public async Task<IChatClient> GetOrCreateClientAsync(AiSettings settings, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_currentClient is not null && _currentSettings == settings)
                return _currentClient;

            return RebuildClientUnsafe(settings);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IChatClient> RestartEngineAsync(AiSettings settings, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return RebuildClientUnsafe(settings);
        }
        finally
        {
            _gate.Release();
        }
    }

    private IChatClient RebuildClientUnsafe(AiSettings settings)
    {
        _currentClient?.Dispose();
        _currentClient = null;

        _currentClient = settings.Provider switch
        {
            AiProvider.Ollama => new OllamaApiClient(
                new Uri(settings.OllamaEndpoint),
                settings.OllamaModel),

            AiProvider.LLamaSharp => new LLamaSharpChatClient(
                settings.GgufModelPath,
                settings.Backend),

            _ => throw new ArgumentOutOfRangeException(nameof(settings))
        };

        _currentSettings = settings;
        return _currentClient;
    }

    public void Dispose()
    {
        _currentClient?.Dispose();
        _gate.Dispose();
    }
}