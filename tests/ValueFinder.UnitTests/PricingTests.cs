using ValueFinder.Services;
using Xunit;

namespace ValueFinder.UnitTests;

public class PricingTests
{
	[Fact]
	public void Median_of_odd_count_is_the_middle_price()
	{
		var estimate = PriceEstimate.From([9m, 1m, 2m]);

		Assert.Equal(1m, estimate.Low);
		Assert.Equal(9m, estimate.High);
		Assert.Equal(2m, estimate.Median);
	}

	[Fact]
	public void Median_of_even_count_averages_the_middle_pair()
	{
		var estimate = PriceEstimate.From([10m, 20m]);

		Assert.Equal(15m, estimate.Median);
	}

	[Fact]
	public void Empty_prices_have_no_estimate()
	{
		var estimate = PriceEstimate.From([]);

		Assert.Null(estimate.Low);
		Assert.Null(estimate.High);
		Assert.Null(estimate.Median);
	}

	[Fact]
	public void Ocr_fallback_uses_the_collection_and_the_first_line()
	{
		var draft = IdentityDraft.FromOcr("Snowbabies", "snowbaby", "Starlight Santa\nDepartment 56");

		Assert.Equal("Starlight Santa", draft.Title);
		Assert.Equal("Snowbabies Starlight Santa", draft.SearchQuery);
		Assert.False(draft.UsedModel);
	}

	[Fact]
	public void Model_error_keeps_the_ocr_search()
	{
		var draft = IdentityDraft.ParseModelJson(
			"""{"error":"Turn on Apple Intelligence in Settings."}""",
			"Coins",
			"coin",
			"1921 MORGAN DOLLAR");

		Assert.Equal("1921 MORGAN DOLLAR", draft.Title);
		Assert.Contains("Coins", draft.SearchQuery);
		Assert.Equal("Turn on Apple Intelligence in Settings.", draft.Notes);
		Assert.False(draft.UsedModel);
	}

	[Theory]
	[InlineData("Snowbabies", "snowbaby")]
	[InlineData("Coins", "coin")]
	[InlineData("Department 56", "department56")]
	[InlineData("Hallmark ornaments", "collectible")]
	public void Collection_names_pick_a_hint(string name, string hint)
	{
		Assert.Equal(hint, IdentityDraft.HintFor(name));
	}

	[Fact]
	public void Sold_listings_link_asks_ebay_for_completed_sales()
	{
		var url = MarketplaceLinks.EbaySold("Snowbabies Starlight");

		Assert.Contains("LH_Sold=1", url);
		Assert.Contains("LH_Complete=1", url);
		Assert.Contains("Snowbabies%20Starlight", url);
	}
}
