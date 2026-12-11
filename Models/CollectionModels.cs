using System.Globalization;
using System.Text.Json.Serialization;

namespace ValueFinder.Models;

public enum ItemStatus
{
	Queued,
	Identifying,
	Pricing,
	Ready,
	Failed
}

public sealed class ItemCollection
{
	public Guid Id { get; set; } = Guid.NewGuid();

	public string Name { get; set; } = string.Empty;

	public string Hint { get; set; } = "collectible";

	public List<SourceChoice> Sources { get; set; } = [];

	public string SourcesReason { get; set; } = string.Empty;

	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
}

public sealed class SourceChoice
{
	public string SourceId { get; set; } = string.Empty;

	public bool Enabled { get; set; }

	public bool Primary { get; set; }
}

public sealed class PriceComp
{
	public string Source { get; set; } = string.Empty;

	public string SourceId { get; set; } = string.Empty;

	public bool Sold { get; set; }

	public string Title { get; set; } = string.Empty;

	public decimal Price { get; set; }

	public string Currency { get; set; } = "USD";

	public string Url { get; set; } = string.Empty;

	public string Condition { get; set; } = string.Empty;

	/// <summary>Left out of the range and median because it is far above the other prices.</summary>
	public bool Outlier { get; set; }

	[JsonIgnore]
	public string PriceLabel => Price.ToString("C", CultureInfo.GetCultureInfo("en-US"));

	[JsonIgnore]
	public string SourceLabel => Source + (Sold ? " · sold" : " · asking") + (Outlier ? " · left out (high)" : string.Empty);
}

public sealed class ValuedItem
{
	public Guid Id { get; set; } = Guid.NewGuid();

	public Guid CollectionId { get; set; }

	public string ImageFileName { get; set; } = string.Empty;

	/// <summary>Photo of the item's box, taken before the item photo. Empty when there is no box photo.</summary>
	public string BoxImageFileName { get; set; } = string.Empty;

	public ItemStatus Status { get; set; } = ItemStatus.Queued;

	public string Title { get; set; } = string.Empty;

	public string Maker { get; set; } = string.Empty;

	public string Year { get; set; } = string.Empty;

	public string Edition { get; set; } = string.Empty;

	public string SearchQuery { get; set; } = string.Empty;

	public string Notes { get; set; } = string.Empty;

	public string OcrText { get; set; } = string.Empty;

	public string? Error { get; set; }

	public string? PriceNote { get; set; }

	public decimal? Low { get; set; }

	public decimal? High { get; set; }

	public decimal? Median { get; set; }

	public string Currency { get; set; } = "USD";

	public List<PriceComp> Comps { get; set; } = [];

	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

	public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;

	[JsonIgnore]
	public string StatusLabel => Status switch
	{
		ItemStatus.Queued => "Waiting",
		ItemStatus.Identifying => "Reading photo",
		ItemStatus.Pricing => "Checking prices",
		ItemStatus.Ready => Median is null ? "No price yet" : "Priced",
		ItemStatus.Failed => "Needs another look",
		_ => Status.ToString()
	};

	[JsonIgnore]
	public string PriceLabel => Median is decimal median
		? median.ToString("C", CultureInfo.GetCultureInfo("en-US"))
		: StatusLabel;

	[JsonIgnore]
	public string RangeLabel => Low is decimal low && High is decimal high
		? low.ToString("C", CultureInfo.GetCultureInfo("en-US")) + " – " + high.ToString("C", CultureInfo.GetCultureInfo("en-US"))
		: string.Empty;

	[JsonIgnore]
	public bool HasBox => !string.IsNullOrWhiteSpace(BoxImageFileName);

	[JsonIgnore]
	public bool IsWorking => Status is ItemStatus.Queued or ItemStatus.Identifying or ItemStatus.Pricing;
}
