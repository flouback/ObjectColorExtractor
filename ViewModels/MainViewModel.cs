using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ObjectColorExtractor.Services;

namespace ObjectColorExtractor.ViewModels;

/// <summary>
/// State and actions of the main page. No MAUI types here, so it is unit-tested
/// as plain .NET (tests/ObjectColorExtractor.Tests).
/// </summary>
public sealed partial class MainViewModel(IIntentExtractor extractor, IModelProvider models) : ObservableObject
{
    private const string PreparingText = "Preparing the model (first run only)...";
    private ModelManifest? _manifest;

    // Extraction
    [ObservableProperty] private string _sentence = string.Empty;
    [ObservableProperty] private string _objectText = string.Empty;
    [ObservableProperty] private string _colorText = string.Empty;
    [ObservableProperty] private string _status = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExtractCommand))]
    private bool _isModelReady;

    // Download panel
    [ObservableProperty] private bool _isDownloadPanelVisible;
    [ObservableProperty] private string _downloadInfo = string.Empty;
    [ObservableProperty] private double _downloadProgress;
    [ObservableProperty] private string _downloadButtonText = "Download model";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand))]
    private bool _isBusy; // downloading, unpacking or reading the manifest

    /// <summary>Call when the page appears: checks the model and prepares the UI.</summary>
    [RelayCommand]
    private async Task InitializeAsync()
    {
        if (IsBusy)
            return;

        switch (models.State)
        {
            case ModelState.Ready:
                IsModelReady = true;
                IsDownloadPanelVisible = false;
                return;

            case ModelState.NeedsUnpack:
                await UnpackAsync();
                return;

            case ModelState.NeedsDownload:
                IsDownloadPanelVisible = true;
                await LoadManifestAsync();
                return;
        }
    }

    private async Task LoadManifestAsync()
    {
        IsBusy = true;
        DownloadInfo = "Checking download size...";
        try
        {
            _manifest ??= await models.GetManifestAsync();
            DownloadInfo = $"{_manifest.Name}: {FormatSize(_manifest.TotalSize)}. Wi-Fi recommended.";
        }
        catch (Exception ex)
        {
            DownloadInfo = $"Could not reach the model server: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UnpackAsync()
    {
        IsBusy = true;
        Status = PreparingText;
        try
        {
            await models.UnpackAsync(new Progress<double>(p => Status = $"{PreparingText} {p:P0}"));
            Status = string.Empty;
            IsModelReady = true;
        }
        catch (Exception ex)
        {
            Status = $"Could not prepare the model: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDownload() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        IsBusy = true;
        try
        {
            _manifest ??= await models.GetManifestAsync();
            long total = _manifest.TotalSize;
            var progress = new Progress<double>(p =>
            {
                DownloadProgress = p;
                DownloadInfo = $"Downloading... {FormatSize((long)(p * total))} of {FormatSize(total)}";
            });

            await models.DownloadAsync(_manifest, progress);
            IsDownloadPanelVisible = false;
            IsModelReady = true;
        }
        catch (Exception ex)
        {
            // Verified chunks are kept, so running the command again resumes.
            DownloadInfo = $"Download stopped: {ex.Message} Tap to resume.";
            DownloadButtonText = "Resume download";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // While it runs, the command itself reports CanExecute = false, which disables the button.
    private bool CanExtract() => IsModelReady;

    [RelayCommand(CanExecute = nameof(CanExtract))]
    private async Task ExtractAsync()
    {
        Status = "Running on device...";
        try
        {
            var result = await extractor.ExtractAsync(Sentence);
            ObjectText = result.Object ?? string.Empty;
            ColorText = result.Color ?? string.Empty;
            Status = string.Empty;
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
    }

    internal static string FormatSize(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024.0 * 1024 * 1024):0.0} GB" : $"{bytes / (1024.0 * 1024):0} MB";
}
