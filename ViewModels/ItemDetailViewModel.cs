using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Models;
using ValueFinder.Services;

namespace ValueFinder.ViewModels;

public partial class ItemDetailViewModel : ObservableObject, IQueryAttributable
{
	readonly CollectionStore _store;
	readonly ValuationWorker _worker;
	Guid _id;
	static readonly CultureInfo Dollars = CultureInfo.GetCultureInfo("en-US");

	public ItemDetailViewModel(CollectionStore store, ValuationWorker worker)
	{
		_store = store;
		_worker = worker;
	}

	public ObservableCollection<PriceComp> Comps { get; } = [];

	[ObservableProperty]
	string _imagePath = string.Empty;

	[ObservableProperty]
	string _title = string.Empty;

	[ObservableProperty]
	string _maker = string.Empty;

	[ObservableProperty]
	string _year = string.Empty;

	[ObservableProperty]
	string _edition = string.Empty;

	[ObservableProperty]
	string _searchQuery = string.Empty;

	[ObservableProperty]
	string _notes = string.Empty;

	[ObservableProperty]
	string _status = string.Empty;

	[ObservableProperty]
	string _median = string.Empty;

	[ObservableProperty]
	string _range = string.Empty;

	[ObservableProperty]
	string _priceNote = string.Empty;

	[ObservableProperty]
	bool _hasLinks;

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (query.TryGetValue("itemId", out var raw) && Guid.TryParse($"{raw}", out var id))
		{
			_id = id;
			Load();
		}
	}

	public void Activate()
	{
		_worker.Updated -= OnUpdated;
		_worker.Updated += OnUpdated;
		Load();
	}

	public void Deactivate() => _worker.Updated -= OnUpdated;

	[RelayCommand]
	void Save()
	{
		if (SaveQuiet())
		{
			Status = "Saved";
		}
	}

	[RelayCommand]
	void RefreshPrices()
	{
		if (!SaveQuiet())
		{
			return;
		}

		_worker.Enqueue(_id, identify: false);
		Status = "Checking prices";
	}

	[RelayCommand]
	void ReadAgain()
	{
		_worker.Enqueue(_id, identify: true);
		Status = "Reading photo";
	}

	[RelayCommand]
	Task OpenEbaySoldAsync() => OpenAsync(MarketplaceLinks.EbaySold(SearchQuery));

	[RelayCommand]
	Task OpenEtsyAsync() => OpenAsync(MarketplaceLinks.Etsy(SearchQuery));

	[RelayCommand]
	Task OpenAuctionsAsync() => OpenAsync(MarketplaceLinks.LiveAuctioneers(SearchQuery));

	[RelayCommand]
	async Task OpenCompAsync(PriceComp? comp)
	{
		if (comp is null || !Uri.TryCreate(comp.Url, UriKind.Absolute, out var uri))
		{
			return;
		}

		await Launcher.Default.OpenAsync(uri);
	}

	void OnUpdated(ValuedItem item)
	{
		if (item.Id != _id)
		{
			return;
		}

		MainThread.BeginInvokeOnMainThread(() => Apply(item));
	}

	void Load()
	{
		var item = _store.Find(_id);
		if (item is not null)
		{
			Apply(item);
		}
	}

	void Apply(ValuedItem item)
	{
		ImagePath = _store.ImagePath(item);
		Title = item.Title;
		Maker = item.Maker;
		Year = item.Year;
		Edition = item.Edition;
		SearchQuery = item.SearchQuery;
		Notes = item.Notes;
		Status = string.IsNullOrWhiteSpace(item.Error) ? item.StatusLabel : item.Error;
		Median = item.Median is decimal median ? median.ToString("C", Dollars) : "—";
		Range = item.Low is decimal low && item.High is decimal high
			? low.ToString("C", Dollars) + " – " + high.ToString("C", Dollars)
			: string.Empty;
		PriceNote = item.PriceNote ?? string.Empty;
		HasLinks = !string.IsNullOrWhiteSpace(item.SearchQuery);
		Comps.Clear();
		foreach (var comp in item.Comps)
		{
			Comps.Add(comp);
		}
	}

	bool SaveQuiet()
	{
		var item = _store.Find(_id);
		if (item is null)
		{
			return false;
		}

		item.Title = Title.Trim();
		item.Maker = Maker.Trim();
		item.Year = Year.Trim();
		item.Edition = Edition.Trim();
		item.SearchQuery = SearchQuery.Trim();
		item.Notes = Notes.Trim();
		_store.SaveItem(item);
		return true;
	}

	static async Task OpenAsync(string url)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
		{
			await Launcher.Default.OpenAsync(uri);
		}
	}
}
