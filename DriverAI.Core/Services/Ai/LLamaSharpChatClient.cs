using System.Runtime.CompilerServices;
using System.Text;
using DriverAI.Core.Models;
using LLama;
using LLama.Common;
using LLama.Native;
using Microsoft.Extensions.AI;

namespace DriverAI.Core.Services.Ai;

public sealed class LLamaSharpChatClient : IChatClient
{
    private readonly LLamaWeights _weights;
    private readonly LLamaContext _context;
    private readonly InteractiveExecutor _executor;
    private readonly string _modelPath;

    public LLamaSharpChatClient(string modelPath, LLamaBackend backend)
    {
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
            throw new FileNotFoundException("GGUF model file not found.", modelPath);

        _modelPath = modelPath;
        ConfigureBackend(backend);

        var parameters = new ModelParams(modelPath)
        {
            ContextSize = 4096,
            GpuLayerCount = backend == LLamaBackend.Cpu ? 0 : 35
        };

        _weights = LLamaWeights.LoadFromFile(parameters);
        _context = _weights.CreateContext(parameters);
        _executor = new InteractiveExecutor(_context);
    }

    public ChatClientMetadata Metadata => new(
        providerName: "LLamaSharp",
        defaultModelId: Path.GetFileName(_modelPath));

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        await foreach (var update in GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            sb.Append(update.Text);
        }

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, sb.ToString()));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var prompt = FormatPrompt(messages);
        var inferenceParams = new InferenceParams
        {
            MaxTokens = options?.MaxOutputTokens ?? 1024,
            AntiPrompts = ["User:", "System:", "###"]
        };

        await foreach (var token in _executor.InferAsync(prompt, inferenceParams, cancellationToken))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, token);
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(IChatClient) ? this : null;

    public void Dispose()
    {
        _context.Dispose();
        _weights.Dispose();
    }

    private static void ConfigureBackend(LLamaBackend backend)
    {
        NativeLibraryConfig.All.WithAutoFallback(true);

        switch (backend)
        {
            case LLamaBackend.Cpu:
                NativeLibraryConfig.All.WithCuda(false).WithVulkan(false);
                break;
            case LLamaBackend.Cuda:
                NativeLibraryConfig.All.WithCuda(true).WithVulkan(false);
                break;
            case LLamaBackend.Vulkan:
                NativeLibraryConfig.All.WithCuda(false).WithVulkan(true);
                break;
        }
    }

    private static string FormatPrompt(IEnumerable<ChatMessage> messages)
    {
        var sb = new StringBuilder();
        foreach (var msg in messages)
        {
            var role = msg.Role == ChatRole.System ? "System"
                : msg.Role == ChatRole.User ? "User"
                : "Assistant";
            sb.AppendLine($"{role}: {msg.Text}");
        }
        sb.Append("Assistant: ");
        return sb.ToString();
    }
}