using ObjectColorExtractor.Services;
using ObjectColorExtractor.ViewModels;

namespace ObjectColorExtractor.Tests;

public sealed class MainViewModelTests
{
    private sealed class FakeExtractor(ExtractionResult result) : IIntentExtractor
    {
        public string? LastSentence { get; private set; }
        public Task<ExtractionResult> ExtractAsync(string sentence, CancellationToken ct = default)
        {
            LastSentence = sentence;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeModels(ModelState state) : IModelProvider
    {
        public ModelState State { get; set; } = state;
        public bool FailDownload { get; set; }
        public ModelManifest Manifest { get; } = new("test-model", 500L * 1024 * 1024, []);

        public Task<ModelManifest> GetManifestAsync(CancellationToken ct = default) => Task.FromResult(Manifest);

        public Task DownloadAsync(ModelManifest manifest, IProgress<double>? progress = null, CancellationToken ct = default)
        {
            if (FailDownload) throw new HttpRequestException("network lost.");
            State = ModelState.Ready;
            return Task.CompletedTask;
        }

        public Task UnpackAsync(IProgress<double>? progress = null, CancellationToken ct = default)
        {
            State = ModelState.Ready;
            return Task.CompletedTask;
        }
    }

    private static readonly ExtractionResult BlueSquare = new("square", "blue");

    [Fact]
    public async Task Ready_model_enables_extract_and_hides_download_panel()
    {
        var vm = new MainViewModel(new FakeExtractor(BlueSquare), new FakeModels(ModelState.Ready));

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.True(vm.ExtractCommand.CanExecute(null));
        Assert.False(vm.IsDownloadPanelVisible);
    }

    [Fact]
    public async Task Missing_model_shows_panel_with_size_and_keeps_extract_disabled()
    {
        var vm = new MainViewModel(new FakeExtractor(BlueSquare), new FakeModels(ModelState.NeedsDownload));

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.True(vm.IsDownloadPanelVisible);
        Assert.Equal("test-model: 500 MB. Wi-Fi recommended.", vm.DownloadInfo);
        Assert.False(vm.ExtractCommand.CanExecute(null));
        Assert.True(vm.DownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task Download_success_enables_extract()
    {
        var vm = new MainViewModel(new FakeExtractor(BlueSquare), new FakeModels(ModelState.NeedsDownload));
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.DownloadCommand.ExecuteAsync(null);

        Assert.False(vm.IsDownloadPanelVisible);
        Assert.True(vm.ExtractCommand.CanExecute(null));
    }

    [Fact]
    public async Task Download_failure_offers_resume()
    {
        var models = new FakeModels(ModelState.NeedsDownload) { FailDownload = true };
        var vm = new MainViewModel(new FakeExtractor(BlueSquare), models);
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.DownloadCommand.ExecuteAsync(null);

        Assert.Equal("Resume download", vm.DownloadButtonText);
        Assert.Contains("network lost.", vm.DownloadInfo);
        Assert.False(vm.ExtractCommand.CanExecute(null));
        Assert.True(vm.DownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task Bundled_model_is_unpacked_on_initialize()
    {
        var vm = new MainViewModel(new FakeExtractor(BlueSquare), new FakeModels(ModelState.NeedsUnpack));

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.False(vm.IsDownloadPanelVisible);
        Assert.True(vm.ExtractCommand.CanExecute(null));
    }

    [Fact]
    public async Task Extract_shows_object_and_color()
    {
        var extractor = new FakeExtractor(BlueSquare);
        var vm = new MainViewModel(extractor, new FakeModels(ModelState.Ready)) { Sentence = "I want a blue square" };
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.ExtractCommand.ExecuteAsync(null);

        Assert.Equal("I want a blue square", extractor.LastSentence);
        Assert.Equal("square", vm.ObjectText);
        Assert.Equal("blue", vm.ColorText);
        Assert.Equal(string.Empty, vm.Status);
    }

    [Fact]
    public async Task Missing_field_is_shown_empty()
    {
        var vm = new MainViewModel(new FakeExtractor(new("car", null)), new FakeModels(ModelState.Ready));
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.ExtractCommand.ExecuteAsync(null);

        Assert.Equal("car", vm.ObjectText);
        Assert.Equal(string.Empty, vm.ColorText);
    }
}
