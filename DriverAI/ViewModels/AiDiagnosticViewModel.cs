using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.Core.Services.Ai;
using Microsoft.Extensions.AI;

namespace DriverAI.ViewModels;

public sealed partial class AiChatMessageItem : ObservableObject
{
    public string Role { get; }
    public bool IsUser => string.Equals(Role, "User", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    private string _content;

    public AiChatMessageItem(string role, string content)
    {
        Role = role;
        _content = content;
    }
}

public sealed partial class AiDiagnosticViewModel : ObservableObject
{
    private readonly AiChatClientManager _clientManager;
    private readonly DriverDiagnosticPromptBuilder _promptBuilder;
    private readonly ISettingsService _settingsService;
    private CancellationTokenSource? _cts;

    public ObservableCollection<AiChatMessageItem> Messages { get; } = [];
    public IReadOnlyList<AiProvider> ProviderOptions { get; } = Enum.GetValues<AiProvider>();
    public IReadOnlyList<LLamaBackend> BackendOptions { get; } = Enum.GetValues<LLamaBackend>();

    [ObservableProperty] private AiProvider _selectedProvider = AiProvider.Ollama;
    [ObservableProperty] private LLamaBackend _selectedBackend = LLamaBackend.Cpu;
    [ObservableProperty] private string _ollamaEndpoint = "http://localhost:11434";
    [ObservableProperty] private string _ollamaModel = "llama3.2";
    [ObservableProperty] private string _ggufModelPath = string.Empty;
    [ObservableProperty] private string _userInput = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private DriverInfo? _activeDriver;

    public AiDiagnosticViewModel(
     AiChatClientManager clientManager,
     DriverDiagnosticPromptBuilder promptBuilder,
     ISettingsService settingsService)
    {
        _clientManager = clientManager;
        _promptBuilder = promptBuilder;
        _settingsService = settingsService;

        var ai = _settingsService.Current.Ai;
        _selectedProvider = ai.Provider;
        _selectedBackend = ai.Backend;
        _ollamaEndpoint = ai.OllamaEndpoint;
        _ollamaModel = ai.OllamaModel;
        _ggufModelPath = ai.GgufModelPath;
    }

    private AiSettings BuildAiSettings() => new()
    {
        Provider = SelectedProvider,
        Backend = SelectedBackend,
        OllamaEndpoint = OllamaEndpoint,
        OllamaModel = OllamaModel,
        GgufModelPath = GgufModelPath
    };

    [RelayCommand]
    private async Task RestartEngineAsync()
    {
        IsBusy = true;
        StatusMessage = "Restarting AI engine...";
        try
        {
            var aiSettings = BuildAiSettings();
            _settingsService.Current.Ai = aiSettings;
            await _settingsService.SaveAsync(_settingsService.Current);

            await _clientManager.RestartEngineAsync(aiSettings);
            StatusMessage = $"Engine ready ({SelectedProvider} / {SelectedBackend}).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Engine error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SendAsync()
    {
        if (IsBusy || string.IsNullOrWhiteSpace(UserInput))
            return;

        var question = UserInput.Trim();
        UserInput = string.Empty;

        var prompt = ActiveDriver is not null
            ? _promptBuilder.BuildDriverContextPrompt(ActiveDriver, question)
            : question;

        await RunInferenceAsync(displayUserText: question, promptText: prompt);
    }

    [RelayCommand]
    private void ClearChat()
    {
        _cts?.Cancel();
        Messages.Clear();
        ActiveDriver = null;
        StatusMessage = string.Empty;
    }

    public async Task AskAboutDriverAsync(DriverInfo driver)
    {
        ActiveDriver = driver;
        var prompt = _promptBuilder.BuildDriverContextPrompt(driver);
        await RunInferenceAsync(
            displayUserText: $"Diagnose: {driver.DeviceName} ({driver.InfName ?? "No INF"})",
            promptText: prompt);
    }

    public async Task AskAboutPackageAsync(string publishedName, string originalName, string? version, DateOnly? date)
    {
        ActiveDriver = null;
        var prompt = $"Explain what this Windows DriverStore package is, which device or software uses it, and whether it is safe to remove if it is an old duplicate:\n" +
                     $"- Published Name: {publishedName}\n" +
                     $"- Original INF: {originalName}\n" +
                     $"- Version: {version ?? "Unknown"}\n" +
                     $"- Date: {date?.ToString("yyyy-MM-dd") ?? "Unknown"}";

        await RunInferenceAsync(
            displayUserText: $"Explain package: {originalName} ({publishedName})",
            promptText: prompt);
    }

    private async Task RunInferenceAsync(string displayUserText, string promptText)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        IsBusy = true;
        StatusMessage = "Thinking...";

        Messages.Add(new AiChatMessageItem("User", displayUserText));
        var assistantMsg = new AiChatMessageItem("Assistant", string.Empty);
        Messages.Add(assistantMsg);

        try
        {
            var client = await _clientManager.GetOrCreateClientAsync(BuildAiSettings(), ct);
            var lang = _settingsService.Current.Language;
            var chatMessages = new List<ChatMessage>
            {
                new(ChatRole.System, _promptBuilder.BuildSystemPrompt(lang)),
                new(ChatRole.User, promptText)
            };

            await foreach (var update in client.GetStreamingResponseAsync(chatMessages, cancellationToken: ct))
            {
                assistantMsg.Content += update.Text;
            }

            StatusMessage = "Done.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Cancelled.";
        }
        catch (Exception ex)
        {
            assistantMsg.Content = $"Error: {ex.Message}";
            StatusMessage = "Failed.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}