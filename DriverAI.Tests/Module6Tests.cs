using System.Runtime.CompilerServices;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.Core.Services.Ai;
using Microsoft.Extensions.AI;
using Xunit;

namespace DriverAI.Tests;

public sealed class HardwareIdsDatabaseTests
{
    [Fact]
    public void LoadPciIds_And_ResolveHardwareId_ReturnsVendorAndDevice()
    {
        const string pciSample = """
            # Comment line
            10de  NVIDIA Corporation
            	2786  AD104 [GeForce RTX 4070]
            		10de 1731  Some Subdevice
            C 00  Unclassified device
            	00  Non-VGA unclassified device
            """;

        var db = new HardwareIdsDatabase();
        db.LoadPciIds(pciSample);

        var resolved = db.ResolveHardwareId(@"PCI\VEN_10DE&DEV_2786&SUBSYS_173110DE&REV_A1");

        Assert.NotNull(resolved);
        Assert.Contains("NVIDIA Corporation", resolved);
        Assert.Contains("AD104 [GeForce RTX 4070]", resolved);
    }

    [Fact]
    public void LoadUsbIds_And_ResolveHardwareId_ReturnsVendorAndProduct()
    {
        const string usbSample = """
            046d  Logitech, Inc.
            	c52b  Unifying Receiver
            """;

        var db = new HardwareIdsDatabase();
        db.LoadUsbIds(usbSample);

        var resolved = db.ResolveHardwareId(@"USB\VID_046D&PID_C52B&REV_1211");

        Assert.NotNull(resolved);
        Assert.Contains("Logitech, Inc.", resolved);
        Assert.Contains("Unifying Receiver", resolved);
    }

    [Fact]
    public void ResolveHardwareId_ReturnsNull_ForUnknownOrEmptyId()
    {
        var db = new HardwareIdsDatabase();

        Assert.Null(db.ResolveHardwareId(null));
        Assert.Null(db.ResolveHardwareId(""));
        Assert.Null(db.ResolveHardwareId(@"PCI\VEN_FFFF&DEV_FFFF"));
    }
}

public sealed class WindowsErrorCodeTableTests
{
    [Theory]
    [InlineData(0, "CM_PROB_NONE")]
    [InlineData(28, "CM_PROB_FAILED_INSTALL")]
    [InlineData(43, "CM_PROB_FAILED_POST_START")]
    [InlineData(52, "CM_PROB_UNSIGNED_DRIVER")]
    public void Describe_ReturnsKnownErrorName(int code, string expectedName)
    {
        var description = WindowsErrorCodeTable.Describe(code);

        Assert.Contains(expectedName, description);
        Assert.Contains($"Code {code}", description);
    }

    [Fact]
    public void Describe_HandlesUnknownCodeGracefully()
    {
        var description = WindowsErrorCodeTable.Describe(999);

        Assert.Contains("999", description);
        Assert.Contains("Unknown", description);
    }
}

public sealed class DriverDiagnosticPromptBuilderTests
{
    [Theory]
    [InlineData("uk", "Ukrainian")]
    [InlineData("en", "English")]
    public void BuildSystemPrompt_SetsExpectedResponseLanguageAndReadOnlyRules(string lang, string expectedLang)
    {
        var builder = new DriverDiagnosticPromptBuilder(new HardwareIdsDatabase());

        var prompt = builder.BuildSystemPrompt(lang);

        Assert.Contains(expectedLang, prompt);
        Assert.Contains("NEVER output executable scripts", prompt);
    }

    [Fact]
    public void BuildDriverContextPrompt_IncludesResolvedHardwareIdAndErrorCode()
    {
        var db = new HardwareIdsDatabase();
        db.LoadPciIds("10de  NVIDIA Corporation\n\t2786  GeForce RTX 4070");

        var builder = new DriverDiagnosticPromptBuilder(db);
        var driver = new DriverInfo
        {
            Id = "1",
            DeviceName = "NVIDIA GeForce RTX 4070",
            Manufacturer = "NVIDIA",
            Category = DriverCategory.Display,
            DriverVersion = "31.0.15.5123",
            InfName = "oem12.inf",
            IsSigned = true,
            ErrorCode = 43,
            HardwareIds = [@"PCI\VEN_10DE&DEV_2786"]
        };

        var prompt = builder.BuildDriverContextPrompt(driver, "Why did it stop?");

        Assert.Contains("CM_PROB_FAILED_POST_START", prompt);
        Assert.Contains("NVIDIA Corporation", prompt);
        Assert.Contains("GeForce RTX 4070", prompt);
        Assert.Contains("User question: Why did it stop?", prompt);
    }
}

public sealed class AiChatClientTests
{
    [Fact]
    public async Task FakeIChatClient_StreamsResponseUpdates()
    {
        using IChatClient client = new FakeChatClient(["Перевірте ", "живлення ", "пристрою."]);
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, "Respond in Ukrainian."),
            new(ChatRole.User, "Diagnose Code 43.")
        };

        var chunks = new List<string>();
        await foreach (var update in client.GetStreamingResponseAsync(messages))
        {
            if (update.Text is not null)
                chunks.Add(update.Text);
        }

        Assert.Equal("Перевірте живлення пристрою.", string.Concat(chunks));
    }

    [Fact]
    public async Task AiChatClientManager_ThrowsFileNotFound_WhenGgufPathMissing()
    {
        using var manager = new AiChatClientManager();
        var settings = new AiSettings
        {
            Provider = AiProvider.LLamaSharp,
            Backend = LLamaBackend.Cpu,
            GgufModelPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.gguf")
        };

        await Assert.ThrowsAsync<FileNotFoundException>(() => manager.RestartEngineAsync(settings));
    }

    private sealed class FakeChatClient(IEnumerable<string> tokens) : IChatClient
    {
        public ChatClientMetadata Metadata => new("Fake");

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Concat(tokens))));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var token in tokens)
            {
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, token);
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}