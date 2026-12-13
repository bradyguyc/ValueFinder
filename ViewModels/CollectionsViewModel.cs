using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Models;
using ValueFinder.Services;
using ValueFinder.Views;

namespace ValueFinder.ViewModels;

public partial class CollectionsViewModel : ObservableObject
{
	readonly CollectionStore _store;
	readonly ValuationWorker _worker;
	readonly SourcePlanner _planner;

	public CollectionsViewModel(CollectionStore store, ValuationWorker worker, SourcePlanner planner)
	{
		_store = store;
		_worker = worker;
		_planner = planner;
	}

	public ObservableCollection<CollectionRow> Collections { get; } = [];

	public void Activate()
	{
		_worker.Updated -= OnUpdated;
		_worker.Updated += OnUpdated;
		Reload();
	}

	public void Deactivate() => _worker.Updated -= OnUpdated;

	[RelayCommand]
	async Task AddAsync()
	{
		var name = await Shell.Current.DisplayPromptAsync("New collection", "Name the kind of items you are pricing.");
		if (string.IsNullOrWhiteSpace(name))
		{
			return;
		}

		var suggested = ItemCollection.SuggestPrefix(name);
		var prefix = await Shell.Current.DisplayPromptAsync(
			"Item code prefix",
			"Each photo gets a code like " + suggested + "-001. Change the prefix if you like.",
			initialValue: suggested);
		if (prefix is null)
		{
			return;
		}

		var collection = _store.AddCollection(name, prefix);
		Reload();
		_ = _planner.EnsureAsync(collection.Id, CancellationToken.None);
	}

	[RelayCommand]
	async Task OpenAsync(CollectionRow row)
	{
		await Shell.Current.GoToAsync($"{nameof(CollectionDetailPage)}?collectionId={row.Id}");
	}

	[RelayCommand]
	async Task DeleteAsync(CollectionRow row)
	{
		var confirm = await Shell.Current.DisplayAlertAsync(
			"Delete collection",
			"Delete " + row.Name + " and its saved photos?",
			"Delete",
			"Cancel");
		if (!confirm)
		{
			return;
		}

		_store.DeleteCollection(row.Id);
		Reload();
	}

	void OnUpdated(ValuedItem item) => MainThread.BeginInvokeOnMainThread(Reload);

	void Reload()
	{
		var items = _store.Items;
		var rows = _store.Collections
			.OrderBy(collection => collection.Name, StringComparer.CurrentCultureIgnoreCase)
			.Select(collection => new CollectionRow(
				collection,
				items.Count(item => item.CollectionId == collection.Id),
				items.Count(item => item.CollectionId == collection.Id && item.IsWorking)))
			.ToList();
		Collections.Clear();
		foreach (var row in rows)
		{
			Collections.Add(row);
		}
	}
}
