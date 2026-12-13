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

	/// <summary>Short label for item codes, such as SB for Snowbabies. Each photo gets SB-001, SB-002, and so on.</summary>
	public string ItemPrefix { get; set; } = string.Empty;

	/// <summary>Next number to hand out for <see cref="ItemPrefix"/>. Starts at 1.</summary>
	public int NextItemNumber { get; set; } = 1;

	public List<SourceChoice> Sources { get; set; } = [];

	public string SourcesReason { get; set; } = string.Empty;

	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

	public static string SuggestPrefix(string name)
	{
		var key = name.Trim().ToLowerInvariant();
		if (key is "snowbabies" or "snowbaby")
		{
			return "SB";
		}

		if (key is "coins" or "coin")
		{
			return "CN";
		}

		if (key is "department 56" or "department56" or "dept 56")
		{
			return "D56";
		}

		var words = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		if (words.Length >= 2)
		{
			return NormalizePrefix(string.Concat(words.Select(word => word[0])));
		}

		return NormalizePrefix(name.Length <= 3 ? name : name[..3]);
	}

	public static string NormalizePrefix(string prefix)
	{
		var letters = new string(prefix.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
		return letters.Length <= 8 ? letters : letters[..8];
	}

	public static string FormatCode(string prefix, int number)
	{
		var normalized = NormalizePrefix(prefix);
		return string.IsNullOrEmpty(normalized)
			? number.ToString("D3")
			: normalized + "-" + number.ToString("D3");
	}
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

	/// <summary>Collection code such as SB-001. Empty on older items until the store backfills it.</summary>
	public string Code { get; set; } = string.Empty;

	public string ImageFileName { get; set; } = string.Empty;

	/// <summary>Photo of the item's box, taken before the item photo. Empty when there is no box photo.</summary>
	public string BoxImageFileName { get; set; } = string.Empty;

	/// <summary>Further photos of the same item, such as the other pages of a coin album. The first page stays in <see cref="ImageFileName"/>.</summary>
	public List<string> ExtraImageFileNames { get; set; } = [];

	/// <summary>Short collector note for a coin. Empty for other collections. It does not state a price.</summary>
	public string Advice { get; set; } = string.Empty;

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
	public string RangeLabel
	{
		get
		{
			if (Low is decimal low && High is decimal high)
			{
				var dollars = CultureInfo.GetCultureInfo("en-US");
				return low.ToString("C", dollars) + " – " + high.ToString("C", dollars);
			}

			var prices = Comps.Where(comp => !comp.Outlier && comp.Price > 0).Select(comp => comp.Price).ToList();
			if (prices.Count == 0)
			{
				return string.Empty;
			}

			var culture = CultureInfo.GetCultureInfo("en-US");
			return prices.Min().ToString("C", culture) + " – " + prices.Max().ToString("C", culture);
		}
	}

	/// <summary>Median plus low–high range, for collection and queue rows.</summary>
	[JsonIgnore]
	public string PriceSummaryLabel
	{
		get
		{
			var dollars = CultureInfo.GetCultureInfo("en-US");
			if (Median is not decimal median)
			{
				return PriceLabel;
			}

			var text = "Median " + median.ToString("C", dollars);
			if (RangeLabel.Length > 0)
			{
				text += " · Range " + RangeLabel;
			}

			return text;
		}
	}

	[JsonIgnore]
	public bool HasBox => !string.IsNullOrWhiteSpace(BoxImageFileName);

	[JsonIgnore]
	public bool HasExtraPages => ExtraImageFileNames.Count > 0;

	/// <summary>First page plus any further pages. A box photo is separate.</summary>
	[JsonIgnore]
	public int PageCount => 1 + ExtraImageFileNames.Count;

	[JsonIgnore]
	public bool IsWorking => Status is ItemStatus.Queued or ItemStatus.Identifying or ItemStatus.Pricing;
}
