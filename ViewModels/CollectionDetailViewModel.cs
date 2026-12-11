using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Models;
using ValueFinder.Services;
using ValueFinder.Views;

namespace ValueFinder.ViewModels;

public partial class CollectionDetailViewModel : ObservableObject, IQueryAttributable
{
	readonly CollectionStore _store;
	readonly ValuationWorker _worker;
	Guid _collectionId;

	public CollectionDetailViewModel(CollectionStore store, ValuationWorker worker)
	{
		_store = store;
		_worker = worker;
	}

	public ObservableCollection<ItemRow> Items { get; } = [];

	[ObservableProperty]
	string _title = "Collection";

	[ObservableProperty]
	string _banner = string.Empty;

	[ObservableProperty]
	bool _hasBanner;

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (query.TryGetValue("collectionId", out var raw) && Guid.TryParse($"{raw}", out var id))
		{
			_collectionId = id;
			Reload();
		}
	}

	public void Activate()
	{
		_worker.Updated -= OnUpdated;
		_worker.Updated += OnUpdated;
		Reload();
	}

	public void Deactivate() => _worker.Updated -= OnUpdated;

	[RelayCommand]
	async Task CameraAsync()
	{
		if (_collectionId == Guid.Empty)
		{
			return;
		}

		await Shell.Current.GoToAsync($"{nameof(CapturePage)}?collectionId={_collectionId}");
	}

	[RelayCommand]
	async Task SitesAsync()
	{
		if (_collectionId != Guid.Empty)
		{
			await Shell.Current.GoToAsync($"{nameof(CollectionSourcesPage)}?collectionId={_collectionId}");
		}
	}

	[RelayCommand]
	async Task OpenAsync(ItemRow row)
	{
		await Shell.Current.GoToAsync($"{nameof(ItemDetailPage)}?itemId={row.Id}");
	}

	[RelayCommand]
	async Task DeleteAsync(ItemRow row)
	{
		var confirm = await Shell.Current.DisplayAlertAsync("Delete item", "Delete this item, its photos, and its prices?", "Delete", "Cancel");
		if (!confirm)
		{
			return;
		}

		_store.DeleteItem(row.Id);
		var existing = Items.FirstOrDefault(item => item.Id == row.Id);
		if (existing is not null)
		{
			Items.Remove(existing);
		}

		UpdateBanner();
	}

	void OnUpdated(ValuedItem item)
	{
		if (item.CollectionId != _collectionId)
		{
			return;
		}

		MainThread.BeginInvokeOnMainThread(() =>
		{
			var row = Items.FirstOrDefault(candidate => candidate.Id == item.Id);
			if (row is null)
			{
				Items.Insert(0, new ItemRow(item, _store));
			}
			else
			{
				row.Apply(item);
			}

			UpdateBanner();
		});
	}

	void Reload()
	{
		var collection = _store.FindCollection(_collectionId);
		Title = collection?.Name ?? "Collection";
		Items.Clear();
		foreach (var item in _store.ItemsIn(_collectionId))
		{
			Items.Add(new ItemRow(item, _store));
		}

		UpdateBanner();
	}

	void UpdateBanner()
	{
		var working = _store.ItemsIn(_collectionId).Count(item => item.IsWorking);
		Banner = working == 0
			? string.Empty
			: working == 1
				? "1 photo is being priced."
				: working + " photos are being priced.";
		HasBanner = Banner.Length > 0;
	}
}
