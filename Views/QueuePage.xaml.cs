using ValueFinder.Services;
using ValueFinder.ViewModels;

namespace ValueFinder.Views;

public partial class QueuePage : ContentPage
{
	readonly QueueViewModel _viewModel;

	public QueuePage()
	{
		InitializeComponent();
		_viewModel = ServiceHelper.GetService<QueueViewModel>();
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
}
