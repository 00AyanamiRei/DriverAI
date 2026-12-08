using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Resources;
using Microsoft.Extensions.Logging;

namespace DriverAI.ViewModels;

public sealed record CategoryFilterOption(DriverCategory? Category, string Label);
public sealed record AgeFilterOption(int? Years, string Label);

public partial class MainViewModel : ViewModelBase
{
    private readonly IDriverScanner _scanner;
    private readonly ILogger<MainViewModel> _logger;
    private IReadOnlyList<DriverInfo> _allDrivers = [];

    [ObservableProperty]
    private ObservableCollection<DriverInfo> _drivers = [];

    [ObservableProperty]
    private DriverInfo? _selectedDriver;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _statusText = Strings.StatusReady;
    [ObservableProperty]
    private bool _showErrorsOnly;

    [ObservableProperty]
    private bool _showUnsignedOnly;

    [ObservableProperty]
    private bool _showDisconnectedOnly;

    [ObservableProperty]
    private CategoryFilterOption _selectedCategory;

    [ObservableProperty]
    private AgeFilterOption _selectedAge;

    public IReadOnlyList<CategoryFilterOption> CategoryOptions { get; }
    public IReadOnlyList<AgeFilterOption> AgeOptions { get; }

    public MainViewModel(IDriverScanner scanner, ILogger<MainViewModel> logger)
    {
        _scanner = scanner;
        _logger = logger;

        CategoryOptions =
        [
            new(null, Strings.FilterAllCategories),
            .. Enum.GetValues<DriverCategory>().Select(c => new CategoryFilterOption(c, c.ToString()))
        ];
        _selectedCategory = CategoryOptions[0];

        AgeOptions =
        [
            new(null, Strings.FilterAnyAge),
            new(1, string.Format(Strings.FilterOlderThanYears, 1)),
            new(2, string.Format(Strings.FilterOlderThanYears, 2)),
            new(5, string.Format(Strings.FilterOlderThanYears, 5))
        ];
        _selectedAge = AgeOptions[0];
    }

    partial void OnShowErrorsOnlyChanged(bool value) => ApplyFilter();
    partial void OnShowUnsignedOnlyChanged(bool value) => ApplyFilter();
    partial void OnShowDisconnectedOnlyChanged(bool value) => ApplyFilter();
    partial void OnSelectedCategoryChanged(CategoryFilterOption value) => ApplyFilter();
    partial void OnSelectedAgeChanged(AgeFilterOption value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        if (IsScanning) return;

        try
        {
            IsScanning = true;
            StatusText = Strings.StatusScanning;
            _logger.LogInformation("Starting system driver scan.");

            _allDrivers = await _scanner.ScanAsync(cancellationToken);
            ApplyFilter();

            StatusText = string.Format(Strings.StatusFound, _allDrivers.Count);
            _logger.LogInformation("Scan completed. Found {Count} drivers.", _allDrivers.Count);
        }
        catch (OperationCanceledException)
        {
            StatusText = Strings.StatusCancelled;
        }
        catch (Exception ex)
        {
            StatusText = string.Format(Strings.StatusError, ex.Message);
            _logger.LogError(ex, "Driver scan failed.");
        }
        finally
        {
            IsScanning = false;
        }
    }

    private void ApplyFilter()
    {
        IEnumerable<DriverInfo> query = _allDrivers;

        var search = SearchText.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(d =>
                d.DeviceName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (d.Manufacturer?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (d.InfName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                d.HardwareIds.Any(id => id.Contains(search, StringComparison.OrdinalIgnoreCase)));
        }

        if (ShowErrorsOnly)
            query = query.Where(d => d.ErrorCode is > 0);

        if (ShowUnsignedOnly)
            query = query.Where(d => d.IsSigned == false);

        if (ShowDisconnectedOnly)
            query = query.Where(d => d.IsDisconnected);

        if (SelectedCategory.Category is { } category)
            query = query.Where(d => d.Category == category);

        if (SelectedAge.Years is { } years)
        {
            var cutoff = DateOnly.FromDateTime(DateTime.Today.AddYears(-years));
            query = query.Where(d => d.DriverDate is { } date && date < cutoff);
        }

        Drivers = new ObservableCollection<DriverInfo>(query);
    }
}