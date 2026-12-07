using ValueFinder.Services;
using ValueFinder.ViewModels;

namespace ValueFinder.Views;

public partial class CapturePage : ContentPage
{
	readonly CaptureViewModel _viewModel;

	public CapturePage()
	{
		InitializeComponent();
		_viewModel = ServiceHelper.GetService<CaptureViewModel>();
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
}
