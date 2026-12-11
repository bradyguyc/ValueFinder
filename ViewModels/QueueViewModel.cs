using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Models;
using ValueFinder.Services;
using ValueFinder.Views;

namespace ValueFinder.ViewModels;

public partial class QueueViewModel : ObservableObject
{
	readonly CollectionStore _store;
	readonly ValuationWorker _worker;

	public QueueViewModel(CollectionStore store, ValuationWorker worker)
	{
		_store = store;
		_worker = worker;
	}

	public ObservableCollection<ItemRow> Items { get; } = [];

	[ObservableProperty]
	string _emptyMessage = "Photos you take show up here while they are read and priced.";

	public void Activate()
	{
		_worker.Updated -= OnUpdated;
		_worker.Updated += OnUpdated;
		Reload();
	}

	public void Deactivate() => _worker.Updated -= OnUpdated;

	[RelayCommand]
	async Task OpenAsync(ItemRow row)
	{
		await Shell.Current.GoToAsync($"{nameof(ItemDetailPage)}?itemId={row.Id}");
	}

	[RelayCommand]
	async Task DeleteAsync(ItemRow row)
	{
		if (!await Shell.Current.DisplayAlertAsync("Delete item", "Delete this item, its photos, and its prices?", "Delete", "Cancel"))
		{
			return;
		}

		_store.DeleteItem(row.Id);
		Reload();
	}

	void OnUpdated(ValuedItem item) => MainThread.BeginInvokeOnMainThread(Reload);

	void Reload()
	{
		Items.Clear();
		foreach (var item in _store.Items
			.Where(item => item.IsWorking || item.Status == ItemStatus.Failed)
			.OrderBy(item => item.CreatedAt))
		{
			Items.Add(new ItemRow(item, _store));
		}
	}
}
