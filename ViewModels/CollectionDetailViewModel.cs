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
	readonly List<ItemRow> _all = [];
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

	[ObservableProperty]
	string _query = string.Empty;

	[ObservableProperty]
	bool _showSearch;

	[ObservableProperty]
	bool _showEmpty;

	[ObservableProperty]
	string _emptyMessage = "No photos yet. Take a few and they will price in the background.";

	partial void OnQueryChanged(string value) => ShowFiltered();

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
		_all.RemoveAll(item => item.Id == row.Id);
		var existing = Items.FirstOrDefault(item => item.Id == row.Id);
		if (existing is not null)
		{
			Items.Remove(existing);
		}

		UpdateBanner();
		UpdateEmpty();
	}

	void OnUpdated(ValuedItem item)
	{
		if (item.CollectionId != _collectionId)
		{
			return;
		}

		MainThread.BeginInvokeOnMainThread(() =>
		{
			var row = _all.FirstOrDefault(candidate => candidate.Id == item.Id);
			if (row is null)
			{
				row = new ItemRow(item, _store);
				_all.Insert(0, row);
			}
			else
			{
				row.Apply(item);
			}

			var shown = Items.FirstOrDefault(candidate => candidate.Id == item.Id);
			if (row.Matches(Query))
			{
				if (shown is null)
				{
					var index = 0;
					foreach (var candidate in _all)
					{
						if (candidate.Id == row.Id)
						{
							break;
						}

						if (candidate.Matches(Query))
						{
							index++;
						}
					}

					Items.Insert(index, row);
				}
			}
			else if (shown is not null)
			{
				Items.Remove(shown);
			}

			UpdateBanner();
			UpdateEmpty();
		});
	}

	void Reload()
	{
		var collection = _store.FindCollection(_collectionId);
		Title = collection?.Name ?? "Collection";
		ValuedItem? repaired = null;
		_all.Clear();
		foreach (var item in _store.ItemsIn(_collectionId))
		{
			if (collection is not null && IdentityDraft.RepairTitle(item, collection.Name, collection.Hint) && repaired is null)
			{
				repaired = item;
			}

			_all.Add(new ItemRow(item, _store));
		}

		if (repaired is not null)
		{
			_store.SaveItem(repaired);
		}

		ShowFiltered();
		UpdateBanner();
	}

	void ShowFiltered()
	{
		Items.Clear();
		foreach (var row in _all)
		{
			if (row.Matches(Query))
			{
				Items.Add(row);
			}
		}

		ShowSearch = _all.Count > 0;
		UpdateEmpty();
	}

	void UpdateEmpty()
	{
		ShowEmpty = Items.Count == 0;
		EmptyMessage = _all.Count == 0
			? "No photos yet. Take a few and they will price in the background."
			: "Nothing in this collection matches that.";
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
