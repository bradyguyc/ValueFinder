using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Models;
using ValueFinder.Services;

namespace ValueFinder.ViewModels;

public partial class CollectionSourcesViewModel : ObservableObject, IQueryAttributable
{
	readonly CollectionStore _store;
	readonly SourcePlanner _planner;
	readonly ValuationWorker _worker;
	Guid _collectionId;
	bool _loading;

	public CollectionSourcesViewModel(CollectionStore store, SourcePlanner planner, ValuationWorker worker)
	{
		_store = store;
		_planner = planner;
		_worker = worker;
	}

	public ObservableCollection<SourceRow> Readable { get; } = [];

	public ObservableCollection<SourceRow> Links { get; } = [];

	[ObservableProperty]
	string _title = "Sites";

	[ObservableProperty]
	string _itemPrefix = string.Empty;

	[ObservableProperty]
	string _prefixExample = string.Empty;

	[ObservableProperty]
	string _reason = string.Empty;

	[ObservableProperty]
	string _message = string.Empty;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(RecommendCommand))]
	bool _isBusy;

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (query.TryGetValue("collectionId", out var raw) && Guid.TryParse($"{raw}", out var id))
		{
			_collectionId = id;
		}
	}

	public async Task ActivateAsync()
	{
		var collection = _store.FindCollection(_collectionId);
		if (collection is null)
		{
			return;
		}

		Title = collection.Name;
		Message = string.Empty;
		if (collection.Sources.Count == 0)
		{
			IsBusy = true;
			Message = "Choosing sites for this collection...";
			await _planner.EnsureAsync(_collectionId, CancellationToken.None);
			IsBusy = false;
			Message = string.Empty;
		}

		Load();
	}

	[RelayCommand(CanExecute = nameof(CanRecommend))]
	async Task RecommendAsync()
	{
		var collection = _store.FindCollection(_collectionId);
		if (collection is null)
		{
			return;
		}

		IsBusy = true;
		Message = "Asking Apple Intelligence...";
		var recommendation = await _planner.RecommendAsync(collection.Name, collection.Hint, CancellationToken.None);
		collection.Sources = recommendation.Choices;
		collection.SourcesReason = recommendation.Reason;
		_store.SaveCollection(collection);
		IsBusy = false;
		Message = recommendation.UsedModel
			? "Updated with Apple Intelligence's picks."
			: "Apple Intelligence is not available here, so the built-in picks were used.";
		Load();
	}

	bool CanRecommend() => !IsBusy;

	partial void OnItemPrefixChanged(string value)
	{
		if (_loading)
		{
			return;
		}

		var collection = _store.FindCollection(_collectionId);
		if (collection is null)
		{
			return;
		}

		collection.ItemPrefix = ItemCollection.NormalizePrefix(value);
		_store.SaveCollection(collection);
		PrefixExample = "Next photo will be " + ItemCollection.FormatCode(collection.ItemPrefix, collection.NextItemNumber) + ".";
		Message = string.IsNullOrEmpty(collection.ItemPrefix)
			? "Saved. Add a prefix so new photos get codes like SB-001."
			: "Saved. Existing codes stay as they are; new photos use " + collection.ItemPrefix + ".";
	}

	[RelayCommand]
	void Reprice()
	{
		var items = _store.ItemsIn(_collectionId);
		foreach (var item in items)
		{
			_worker.Enqueue(item.Id, identify: false);
		}

		Message = items.Count == 0
			? "There are no photos in this collection yet."
			: "Re-pricing " + items.Count + (items.Count == 1 ? " photo" : " photos") + " in the background.";
	}

	void Load()
	{
		var collection = _store.FindCollection(_collectionId);
		if (collection is null)
		{
			return;
		}

		_loading = true;
		ItemPrefix = collection.ItemPrefix;
		PrefixExample = string.IsNullOrEmpty(collection.ItemPrefix)
			? "Add a short prefix such as SB. New photos get SB-001, SB-002, and so on."
			: "Next photo will be " + ItemCollection.FormatCode(collection.ItemPrefix, collection.NextItemNumber) + ".";
		Reason = collection.SourcesReason;
		Readable.Clear();
		Links.Clear();
		foreach (var choice in PriceSources.Normalize(collection.Sources))
		{
			var source = PriceSources.Find(choice.SourceId)!;
			var row = new SourceRow(source, choice.Enabled, choice.Primary, Save);
			(source.CanRead ? Readable : Links).Add(row);
		}

		_loading = false;
	}

	void Save()
	{
		if (_loading)
		{
			return;
		}

		var collection = _store.FindCollection(_collectionId);
		if (collection is null)
		{
			return;
		}

		collection.Sources = Readable.Concat(Links)
			.Select(row => new SourceChoice { SourceId = row.Id, Enabled = row.Enabled, Primary = row.Enabled && row.Primary })
			.ToList();
		_store.SaveCollection(collection);
		Message = Readable.Any(row => row.Enabled && row.Primary)
			? "Saved. Re-price the collection to use these sites on existing photos."
			: "Saved. With no primary site, every site that matches is used for the price.";
	}
}

public partial class SourceRow : ObservableObject
{
	readonly Action _changed;

	public SourceRow(PriceSource source, bool enabled, bool primary, Action changed)
	{
		Id = source.Id;
		Name = source.Name;
		Detail = source.KindLabel + ". " + source.Description;
		_enabled = enabled;
		_primary = primary;
		_changed = changed;
	}

	public string Id { get; }

	public string Name { get; }

	public string Detail { get; }

	[ObservableProperty]
	bool _enabled;

	[ObservableProperty]
	bool _primary;

	partial void OnEnabledChanged(bool value)
	{
		if (!value && Primary)
		{
			Primary = false;
			return;
		}

		_changed();
	}

	partial void OnPrimaryChanged(bool value)
	{
		if (value && !Enabled)
		{
			Enabled = true;
			return;
		}

		_changed();
	}
}
