using ValueFinder.Services;
using ValueFinder.ViewModels;

namespace ValueFinder.Views;

public partial class CollectionSourcesPage : ContentPage
{
	readonly CollectionSourcesViewModel _viewModel;

	public CollectionSourcesPage()
	{
		InitializeComponent();
		_viewModel = ServiceHelper.GetService<CollectionSourcesViewModel>();
		BindingContext = _viewModel;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		await _viewModel.ActivateAsync();
	}
}
