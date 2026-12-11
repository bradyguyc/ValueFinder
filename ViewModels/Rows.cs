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
		Summary = SummaryFor(items, working);
	}

	public Guid Id { get; }

	public string Name { get; }

	[ObservableProperty]
	string _summary;

	public void Update(int items, int working) => Summary = SummaryFor(items, working);

	static string SummaryFor(int items, int working)
	{
		var noun = items == 1 ? "1 item" : items + " items";
		return working == 0 ? noun : noun + " · " + working + " working";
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
		Detail = item.HasBox ? "Box + item · " + status : status;
		PriceLabel = item.RangeLabel.Length > 0 ? item.PriceLabel + "   (" + item.RangeLabel + ")" : item.PriceLabel;
		if (imagePath is not null)
		{
			ImagePath = imagePath;
		}
	}
}
