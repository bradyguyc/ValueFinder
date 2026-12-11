using Microsoft.Extensions.Logging;
using ValueFinder.Services;
using ValueFinder.ViewModels;

namespace ValueFinder;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

		builder.Services.AddSingleton<CollectionStore>();
		builder.Services.AddSingleton<ItemIdentifier>();
		builder.Services.AddSingleton<WebPageReader>();
		builder.Services.AddSingleton<PriceLookup>();
		builder.Services.AddSingleton<SourcePlanner>();
		builder.Services.AddSingleton<ValuationWorker>();
		builder.Services.AddSingleton<CollectionsViewModel>();
		builder.Services.AddSingleton<QueueViewModel>();
		builder.Services.AddSingleton<SettingsViewModel>();
		builder.Services.AddTransient<CollectionDetailViewModel>();
		builder.Services.AddTransient<CaptureViewModel>();
		builder.Services.AddTransient<ItemDetailViewModel>();
		builder.Services.AddTransient<CollectionSourcesViewModel>();

#if DEBUG
		builder.Logging.AddDebug();
#endif

		var app = builder.Build();
		ServiceHelper.Services = app.Services;
		return app;
	}
}
