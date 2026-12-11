using ValueFinder.Views;

namespace ValueFinder;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
		Routing.RegisterRoute(nameof(CollectionDetailPage), typeof(CollectionDetailPage));
		Routing.RegisterRoute(nameof(CapturePage), typeof(CapturePage));
		Routing.RegisterRoute(nameof(ItemDetailPage), typeof(ItemDetailPage));
		Routing.RegisterRoute(nameof(CollectionSourcesPage), typeof(CollectionSourcesPage));
	}
}
