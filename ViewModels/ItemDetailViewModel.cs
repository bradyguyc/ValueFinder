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

	public ObservableCollection<SiteLink> Links { get; } = [];

	[ObservableProperty]
	string _imagePath = string.Empty;

	[ObservableProperty]
	string _boxImagePath = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ItemOnly))]
	bool _hasBox;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ItemOnly))]
	bool _hasExtraPages;

	[ObservableProperty]
	int _pageCount = 1;

	public ObservableCollection<PhotoFrame> PageImages { get; } = [];

	public bool ItemOnly => !HasBox && !HasExtraPages;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(HasCode))]
	string _code = string.Empty;

	public bool HasCode => !string.IsNullOrWhiteSpace(Code);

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
	[NotifyPropertyChangedFor(nameof(HasAdvice))]
	string _advice = string.Empty;

	public bool HasAdvice => !string.IsNullOrWhiteSpace(Advice);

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
		Status = HasExtraPages ? "Reading album pages" : HasBox ? "Reading box and item" : "Reading photo";
	}

	[RelayCommand]
	async Task DeleteAsync()
	{
		var photos = PageCount <= 1 ? "the photo" : PageCount == 2 && HasBox ? "both photos" : PageCount + " photos";
		if (!await Shell.Current.DisplayAlertAsync("Delete item", $"Delete this item, {photos}, and its prices?", "Delete", "Cancel"))
		{
			return;
		}

		_store.DeleteItem(_id);
		await Shell.Current.GoToAsync("..");
	}

	[RelayCommand]
	async Task OpenLinkAsync(SiteLink? link)
	{
		var source = link is null ? null : PriceSources.Find(link.SourceId);
		if (source is not null && !string.IsNullOrWhiteSpace(SearchQuery))
		{
			await OpenAsync(source.SearchUrl(SearchQuery));
		}
	}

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
		var collectionForName = _store.FindCollection(item.CollectionId);
		if (collectionForName is not null && IdentityDraft.RepairTitle(item, collectionForName.Name, collectionForName.Hint))
		{
			_store.SaveItem(item);
		}

		ImagePath = _store.ImagePath(item);
		BoxImagePath = _store.BoxImagePath(item) ?? string.Empty;
		HasBox = item.HasBox;
		HasExtraPages = item.HasExtraPages;
		PageCount = item.PageCount + (item.HasBox ? 1 : 0);
		PageImages.Clear();
		var pages = _store.PagePaths(item);
		for (var index = 0; index < pages.Count; index++)
		{
			PageImages.Add(new PhotoFrame(pages[index], "Page " + (index + 1)));
		}
		Code = item.Code;
		Title = item.Title;
		Maker = item.Maker;
		Year = item.Year;
		Edition = item.Edition;
		SearchQuery = item.SearchQuery;
		Notes = item.Notes;
		Advice = item.Advice;
		Status = string.IsNullOrWhiteSpace(item.Error) ? item.StatusLabel : item.Error;
		Median = item.Median is decimal median ? median.ToString("C", Dollars) : "—";
		Range = item.RangeLabel.Length > 0 ? "Range " + item.RangeLabel : string.Empty;
		PriceNote = item.PriceNote ?? string.Empty;
		Comps.Clear();
		foreach (var comp in item.Comps)
		{
			Comps.Add(comp);
		}

		Links.Clear();
		var collection = _store.FindCollection(item.CollectionId);
		var choices = collection is null || collection.Sources.Count == 0
			? PriceSources.DefaultsFor(collection?.Hint ?? "collectible")
			: PriceSources.Normalize(collection.Sources);
		foreach (var choice in choices.Where(choice => choice.Enabled))
		{
			Links.Add(new SiteLink(choice.SourceId, PriceSources.Find(choice.SourceId)!.Name));
		}

		HasLinks = !string.IsNullOrWhiteSpace(item.SearchQuery) && Links.Count > 0;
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
		item.Advice = Advice.Trim();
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

public sealed record SiteLink(string SourceId, string Name);

public sealed record PhotoFrame(string ImagePath, string Caption);
