using Microsoft.Extensions.DependencyInjection;
using ValueFinder.Services;

namespace ValueFinder;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell());
		window.Created += (_, _) => ServiceHelper.GetService<ValuationWorker>().EnsureStarted();
		return window;
	}
}
