namespace ValueFinder.Services;

public static class MarketplaceLinks
{
	public static string EbaySold(string query) =>
		"https://www.ebay.com/sch/i.html?_nkw=" + Uri.EscapeDataString(query) + "&LH_Sold=1&LH_Complete=1";

	public static string Etsy(string query) =>
		"https://www.etsy.com/search?q=" + Uri.EscapeDataString(query);

	public static string LiveAuctioneers(string query) =>
		"https://www.liveauctioneers.com/search/?keyword=" + Uri.EscapeDataString(query);
}
