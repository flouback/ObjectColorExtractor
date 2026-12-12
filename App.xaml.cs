using Microsoft.Extensions.DependencyInjection;

namespace ObjectColorExtractor;

public partial class App : Application
{
	private readonly IServiceProvider _services;

	public App(IServiceProvider services)
	{
		_services = services;
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		// Resolve the page through DI so it receives the IIntentExtractor.
		var page = _services.GetRequiredService<MainPage>();
		return new Window(new NavigationPage(page));
	}
}