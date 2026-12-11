using ValueFinder.Models;
using ValueFinder.Services;
using ValueFinder.ViewModels;

namespace ValueFinder.Views;

public partial class ItemDetailPage : ContentPage
{
	readonly ItemDetailViewModel _viewModel;

	public ItemDetailPage()
	{
		InitializeComponent();
		_viewModel = ServiceHelper.GetService<ItemDetailViewModel>();
		BindingContext = _viewModel;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		_viewModel.Activate();
	}

	protected override void OnDisappearing()
	{
		_viewModel.Deactivate();
		base.OnDisappearing();
	}

	void OnOpenLink(object? sender, EventArgs e)
	{
		if (sender is BindableObject { BindingContext: SiteLink link })
		{
			_viewModel.OpenLinkCommand.Execute(link);
		}
	}

	void OnOpenComp(object? sender, TappedEventArgs e)
	{
		if (sender is BindableObject { BindingContext: PriceComp comp })
		{
			_viewModel.OpenCompCommand.Execute(comp);
		}
	}
}
