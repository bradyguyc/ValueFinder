using ValueFinder.Services;
using ValueFinder.ViewModels;

namespace ValueFinder.Views;

public partial class SettingsPage : ContentPage
{
	readonly SettingsViewModel _viewModel;

	public SettingsPage()
	{
		InitializeComponent();
		_viewModel = ServiceHelper.GetService<SettingsViewModel>();
		BindingContext = _viewModel;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		await _viewModel.ActivateAsync();
	}
}
