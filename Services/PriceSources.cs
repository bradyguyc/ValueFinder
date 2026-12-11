using ValueFinder.Models;

namespace ValueFinder.Services;

public enum PriceKind
{
	Sold,
	Asking,
	Retail
}

/// <summary>
/// A place to look up prices. Readable sources are loaded in a hidden web view and read by
/// Resources/Raw/price-reader.js using the card, price, and title selectors. A card is skipped unless
/// its text contains <see cref="CardText"/>, when that is set. The rest hide prices until you sign in,
/// so the app only links to them.
/// </summary>
public sealed record PriceSource(
	string Id,
	string Name,
	PriceKind Kind,
	bool CanRead,
	string Description,
	string UrlFormat,
	string Card = "",
	string Price = "",
	string Title = "",
	string CardText = "")
{
	public string SearchUrl(string query) => string.Format(UrlFormat, Uri.EscapeDataString(query.Trim()));

	public string KindLabel => Kind switch
	{
		PriceKind.Sold => "Sold prices",
		PriceKind.Retail => "Dealer prices",
		_ => "Asking prices"
	};
}

public static class PriceSources
{
	public static IReadOnlyList<PriceSource> All { get; } =
	[
		new("ebay", "eBay", PriceKind.Asking, true,
			"Current eBay listings. The most listings for almost any collectible.",
			"https://www.ebay.com/sch/i.html?_nkw={0}",
			Card: "ul.srp-results > li.s-card, ul.srp-results > li.su-item-card",
			Price: ".s-card__price, .su-item-card__price-container .primary",
			Title: ".s-card__title, .su-item-card__title, [class*=\"card__title\"]"),
		new("mercari-sold", "Mercari sold", PriceKind.Sold, true,
			"What items actually sold for on Mercari.",
			"https://www.mercari.com/search/?keyword={0}&itemStatuses=2",
			Card: "[data-testid=\"Search-items\"] [data-testid=\"ProductThumbWrapper\"]",
			Price: "[data-testid=\"ItemPrice\"]", Title: "img[alt]", CardText: "SOLD"),
		new("etsy", "Etsy", PriceKind.Asking, true,
			"Vintage and handmade listings. Strong for figurines and decor.",
			"https://www.etsy.com/search?q={0}"),
		new("google-shopping", "Google Shopping", PriceKind.Asking, true,
			"Listings from many stores at once, including Walmart, Poshmark, and dealers.",
			"https://www.google.com/search?tbm=shop&q={0}"),
		new("replacements", "Replacements", PriceKind.Retail, true,
			"Dealer prices for figurines, china, and Department 56 pieces.",
			"https://www.replacements.com/search?query={0}",
			Card: ".pattern-block .product-photo", Price: ".search__price > span", Title: ".product-description"),
		new("ebay-sold", "eBay sold", PriceKind.Sold, false,
			"eBay completed sales. eBay asks you to sign in to see them.",
			"https://www.ebay.com/sch/i.html?_nkw={0}&LH_Sold=1&LH_Complete=1"),
		new("heritage", "Heritage Auctions", PriceKind.Sold, false,
			"Auction results, especially coins. Prices show after a free sign-in.",
			"https://www.ha.com/c/search/results.zx?term={0}&archive_state=5327&sold_status=1526&mode=archive"),
		new("liveauctioneers", "LiveAuctioneers", PriceKind.Sold, false,
			"Auction house results. Prices show after you sign in.",
			"https://www.liveauctioneers.com/search/?keyword={0}&status=archive"),
		new("worthpoint", "WorthPoint", PriceKind.Sold, false,
			"Archive of past sales. Most prices need a paid account.",
			"https://www.worthpoint.com/inventory/search?query={0}")
	];

	public static PriceSource? Find(string id) =>
		All.FirstOrDefault(source => string.Equals(source.Id, id, StringComparison.OrdinalIgnoreCase));

	/// <summary>Built-in picks used when Apple Intelligence cannot recommend sites.</summary>
	public static List<SourceChoice> DefaultsFor(string hint) => hint switch
	{
		"coin" => Build(["ebay", "mercari-sold"], ["google-shopping"], ["ebay-sold", "heritage"]),
		"snowbaby" => Build(["mercari-sold", "ebay"], ["etsy", "replacements", "google-shopping"], ["ebay-sold", "worthpoint"]),
		"department56" => Build(["mercari-sold", "ebay"], ["replacements", "etsy", "google-shopping"], ["ebay-sold", "worthpoint"]),
		_ => Build(["mercari-sold", "ebay"], ["etsy", "google-shopping"], ["ebay-sold", "liveauctioneers"])
	};

	public static string DefaultReason(string hint) => hint switch
	{
		"coin" => "Coins sell mostly on eBay, and Heritage has the auction record.",
		"snowbaby" or "department56" => "Department 56 pieces sell on Mercari and eBay, and Replacements shows dealer prices.",
		_ => "Mercari sold and eBay cover most collectibles. Etsy and Google Shopping add more listings."
	};

	/// <summary>
	/// Turns a model recommendation into a full list. Unknown ids are dropped, and if nothing
	/// readable is primary the built-in picks for the hint are used instead.
	/// </summary>
	public static List<SourceChoice> FromRecommendation(
		IEnumerable<string> primary,
		IEnumerable<string> alsoRead,
		IEnumerable<string> links,
		string hint)
	{
		var choices = Build(primary, alsoRead, links);
		return choices.Any(choice => choice.Primary) ? choices : DefaultsFor(hint);
	}

	/// <summary>Link-only sites are never primary or read; readable sites are never link-only.</summary>
	public static List<SourceChoice> Build(
		IEnumerable<string> primary,
		IEnumerable<string> alsoRead,
		IEnumerable<string> links)
	{
		var primarySet = Ids(primary).Where(id => Find(id)!.CanRead).ToHashSet();
		var enabled = primarySet
			.Concat(Ids(alsoRead).Where(id => Find(id)!.CanRead))
			.Concat(Ids(links).Where(id => !Find(id)!.CanRead))
			.ToHashSet();
		return All.Select(source => new SourceChoice
		{
			SourceId = source.Id,
			Enabled = enabled.Contains(source.Id),
			Primary = primarySet.Contains(source.Id)
		}).ToList();
	}

	/// <summary>Adds sites that are new to the catalog and drops ones that were removed.</summary>
	public static List<SourceChoice> Normalize(IReadOnlyList<SourceChoice> saved)
	{
		return All.Select(source =>
		{
			var existing = saved.FirstOrDefault(choice => choice.SourceId == source.Id);
			return new SourceChoice
			{
				SourceId = source.Id,
				Enabled = existing?.Enabled ?? false,
				Primary = source.CanRead && existing is { Enabled: true, Primary: true }
			};
		}).ToList();
	}

	static IEnumerable<string> Ids(IEnumerable<string> ids) =>
		ids.Select(id => id.Trim().ToLowerInvariant())
			.Where(id => Find(id) is not null)
			.Distinct();
}
