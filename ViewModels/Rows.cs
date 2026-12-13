using CommunityToolkit.Mvvm.ComponentModel;
using ValueFinder.Models;
using ValueFinder.Services;

namespace ValueFinder.ViewModels;

public partial class CollectionRow : ObservableObject
{
	public CollectionRow(ItemCollection collection, int items, int working)
	{
		Id = collection.Id;
		Name = collection.Name;
		Summary = SummaryFor(collection.ItemPrefix, items, working);
	}

	public Guid Id { get; }

	public string Name { get; }

	[ObservableProperty]
	string _summary;

	public void Update(string itemPrefix, int items, int working) => Summary = SummaryFor(itemPrefix, items, working);

	static string SummaryFor(string itemPrefix, int items, int working)
	{
		var bits = new List<string>();
		if (!string.IsNullOrWhiteSpace(itemPrefix))
		{
			bits.Add(itemPrefix + "-###");
		}

		bits.Add(items == 1 ? "1 item" : items + " items");
		if (working > 0)
		{
			bits.Add(working + " working");
		}

		return string.Join(" · ", bits);
	}
}

public partial class ItemRow : ObservableObject
{
	public ItemRow(ValuedItem item, CollectionStore store)
	{
		Id = item.Id;
		BoxImagePath = store.BoxImagePath(item) ?? string.Empty;
		HasBox = item.HasBox;
		Apply(item, store.ImagePath(item));
	}

	public Guid Id { get; }

	[ObservableProperty]
	string _title = string.Empty;

	[ObservableProperty]
	string _detail = string.Empty;

	[ObservableProperty]
	string _priceLabel = string.Empty;

	[ObservableProperty]
	string _imagePath = string.Empty;

	public string BoxImagePath { get; }

	public bool HasBox { get; }

	public void Apply(ValuedItem item, string? imagePath = null)
	{
		Title = string.IsNullOrWhiteSpace(item.Title) ? "Untitled item" : item.Title;
		var status = item.Status == ItemStatus.Failed && !string.IsNullOrWhiteSpace(item.Error)
			? item.Error
			: item.StatusLabel;
		var bits = new List<string>();
		if (!string.IsNullOrWhiteSpace(item.Code))
		{
			bits.Add(item.Code);
		}

		if (item.HasExtraPages)
		{
			bits.Add(item.PageCount + " pages");
		}
		else if (item.HasBox)
		{
			bits.Add("Box + item");
		}

		bits.Add(status);
		Detail = string.Join(" · ", bits);
		PriceLabel = item.PriceSummaryLabel;
		_matchText = string.Join('\n', item.Code, item.Title, item.Maker, item.Year, item.Edition, item.SearchQuery);
		if (imagePath is not null)
		{
			ImagePath = imagePath;
		}
	}

	public bool Matches(string query) =>
		CollectionSearch.Matches(_matchText, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, query);

	string _matchText = string.Empty;
}
