using ValueFinder.Services;
using ValueFinder.ViewModels;

namespace ValueFinder.Views;

public partial class CollectionDetailPage : ContentPage
{
	readonly CollectionDetailViewModel _viewModel;

	public CollectionDetailPage()
	{
		InitializeComponent();
		_viewModel = ServiceHelper.GetService<CollectionDetailViewModel>();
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

	void OnOpen(object? sender, TappedEventArgs e)
	{
		if (sender is BindableObject { BindingContext: ItemRow row })
		{
			_viewModel.OpenCommand.Execute(row);
		}
	}

	void OnDelete(object? sender, EventArgs e)
	{
		if (sender is BindableObject { BindingContext: ItemRow row })
		{
			_viewModel.DeleteCommand.Execute(row);
		}
	}
}
