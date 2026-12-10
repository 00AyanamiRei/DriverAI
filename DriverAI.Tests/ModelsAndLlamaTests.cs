using DriverAI.Core.Models;
using DriverAI.Core.Services.Ai;
using Xunit;

namespace DriverAI.Tests;

public sealed class ModelsAndLlamaTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void LLamaSharpChatClient_EmptyModelPath_ThrowsFileNotFoundException(string path)
    {
        Assert.Throws<FileNotFoundException>(() =>
            new LLamaSharpChatClient(path, LLamaBackend.Cpu));
    }

    [Fact]
    public void LLamaSharpChatClient_MissingModelFile_ThrowsFileNotFoundException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.gguf");

        Assert.Throws<FileNotFoundException>(() =>
            new LLamaSharpChatClient(missingPath, LLamaBackend.Cpu));
    }
}