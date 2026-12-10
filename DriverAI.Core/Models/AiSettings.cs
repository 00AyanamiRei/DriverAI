namespace DriverAI.Core.Models;

public enum AiProvider
{
    Ollama,
    LLamaSharp
}

public enum LLamaBackend
{
    Cpu,
    Cuda,
    Vulkan
}

public sealed record AiSettings
{
    public AiProvider Provider { get; init; } = AiProvider.Ollama;
    public LLamaBackend Backend { get; init; } = LLamaBackend.Cpu;
    public string OllamaEndpoint { get; init; } = "http://localhost:11434";
    public string OllamaModel { get; init; } = "llama3.2";
    public string GgufModelPath { get; init; } = string.Empty;
}