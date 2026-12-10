using System.ComponentModel;
using System.Globalization;
using DriverAI.Resources;

namespace DriverAI.Services;

public sealed class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] =>
        Strings.ResourceManager.GetString(key, Strings.Culture) ?? $"[{key}]";

    public void SetLanguage(string lang)
    {
        var culture = new CultureInfo(lang is "en" ? "en-US" : "uk-UA");
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Strings.Culture = culture;

        // Оновлює всі {Binding [Key]} у відкритих вікнах
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }
}