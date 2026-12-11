using ValueFinder.Models;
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
	public void Box_text_comes_before_item_text()
	{
		Assert.Equal("Colonial Church\n51195\nDept 56", IdentityDraft.JoinText(" Colonial Church\n51195 ", "Dept 56"));
		Assert.Equal("Dept 56", IdentityDraft.JoinText("", "Dept 56"));
		Assert.Equal("Colonial Church", IdentityDraft.JoinText("Colonial Church", "  "));
	}

	[Fact]
	public void Ocr_fallback_names_the_item_from_its_box()
	{
		var text = IdentityDraft.JoinText("Colonial Church\n51195", "Department 56");

		var draft = IdentityDraft.FromOcr("Department 56", "department56", text);

		Assert.Equal("Colonial Church", draft.Title);
		Assert.Equal("Department 56 Colonial Church", draft.SearchQuery);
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
		var url = PriceSources.Find("ebay-sold")!.SearchUrl("Snowbabies Starlight");

		Assert.Contains("LH_Sold=1", url);
		Assert.Contains("LH_Complete=1", url);
		Assert.Contains("Snowbabies%20Starlight", url);
	}

	[Theory]
	[InlineData("coin")]
	[InlineData("snowbaby")]
	[InlineData("department56")]
	[InlineData("collectible")]
	public void Default_sites_have_a_readable_primary_and_no_primary_links(string hint)
	{
		var choices = PriceSources.DefaultsFor(hint);

		Assert.Equal(PriceSources.All.Count, choices.Count);
		Assert.Contains(choices, choice => choice.Primary && PriceSources.Find(choice.SourceId)!.CanRead);
		Assert.DoesNotContain(choices, choice => choice.Primary && !PriceSources.Find(choice.SourceId)!.CanRead);
		Assert.DoesNotContain(choices, choice => choice.Primary && !choice.Enabled);
	}

	[Fact]
	public void Recommendation_drops_unknown_ids_and_never_makes_a_link_primary()
	{
		var choices = PriceSources.FromRecommendation(
			["heritage", "made-up-site", "mercari-sold"],
			["etsy"],
			["heritage", "ebay"],
			"coin");

		Assert.Equal(["mercari-sold"], choices.Where(c => c.Primary).Select(c => c.SourceId));
		Assert.True(choices.Single(c => c.SourceId == "etsy").Enabled);
		Assert.True(choices.Single(c => c.SourceId == "heritage").Enabled);
		Assert.False(choices.Single(c => c.SourceId == "ebay").Enabled);
	}

	[Fact]
	public void Recommendation_without_a_readable_primary_falls_back_to_defaults()
	{
		var choices = PriceSources.FromRecommendation(["worthpoint"], [], [], "coin");

		Assert.Equal(
			PriceSources.DefaultsFor("coin").Where(c => c.Primary).Select(c => c.SourceId),
			choices.Where(c => c.Primary).Select(c => c.SourceId));
	}

	[Fact]
	public void Normalize_adds_new_sites_and_clears_primary_on_disabled_sites()
	{
		var choices = PriceSources.Normalize(
		[
			new SourceChoice { SourceId = "ebay", Enabled = false, Primary = true },
			new SourceChoice { SourceId = "retired-site", Enabled = true, Primary = true }
		]);

		Assert.Equal(PriceSources.All.Count, choices.Count);
		Assert.False(choices.Single(c => c.SourceId == "ebay").Primary);
		Assert.DoesNotContain(choices, c => c.SourceId == "retired-site");
	}

	[Fact]
	public void Relevant_keeps_matching_titles_and_drops_lots_and_duplicates()
	{
		var comps = new List<PriceComp>
		{
			Comp("ebay", "Department 56 Snow Village Colonial Church 1992", 45),
			Comp("ebay", "Department 56 Snow Village Colonial Church 1992", 45),
			Comp("ebay", "Lot of 6 Department 56 Snow Village churches", 120),
			Comp("etsy", "Lemax Christmas train set", 30),
			Comp("mercari-sold", "Dept 56 Snow Village Colonial Church lighted", 25, sold: true)
		};

		var relevant = PriceSummary.Relevant(comps, "Department 56 Snow Village Colonial Church");

		Assert.Equal([45m, 25m], relevant.Select(c => c.Price));
	}

	[Fact]
	public void Summary_uses_primary_sites_for_the_range_and_median()
	{
		var comps = new List<PriceComp>
		{
			Comp("mercari-sold", "Colonial Church", 20, sold: true),
			Comp("mercari-sold", "Colonial Church", 40, sold: true),
			Comp("etsy", "Colonial Church", 300)
		};

		var summary = PriceSummary.From(comps, new HashSet<string> { "mercari-sold" });

		Assert.True(summary.UsedPrimary);
		Assert.Equal(20m, summary.Estimate.Low);
		Assert.Equal(40m, summary.Estimate.High);
		Assert.Equal(30m, summary.Estimate.Median);
		Assert.Contains("2 sold prices from Mercari sold", summary.Note);
		Assert.Contains("$20.00 to $40.00", summary.Note);
	}

	[Fact]
	public void Summary_falls_back_to_every_site_when_no_primary_matched()
	{
		var comps = new List<PriceComp> { Comp("etsy", "Colonial Church", 50) };

		var summary = PriceSummary.From(comps, new HashSet<string> { "mercari-sold" });

		Assert.False(summary.UsedPrimary);
		Assert.Equal(50m, summary.Estimate.Median);
		Assert.Contains("None of the primary sites matched", summary.Note);
	}

	[Fact]
	public void Unusually_high_prices_are_left_out_of_the_range_and_median()
	{
		var comps = new[] { 12m, 15m, 18m, 20m, 22m, 25m, 30m, 1399m }
			.Select(price => Comp("ebay", "Snowbabies 7905-0", price))
			.ToList();

		var summary = PriceSummary.From(comps, new HashSet<string> { "ebay" });

		Assert.Equal(12m, summary.Estimate.Low);
		Assert.Equal(30m, summary.Estimate.High);
		Assert.Equal(20m, summary.Estimate.Median);
		Assert.True(comps.Single(comp => comp.Price == 1399m).Outlier);
		Assert.Equal(1, comps.Count(comp => comp.Outlier));
		Assert.Contains("Left out 1 unusually high price, up to $1,399.00.", summary.Note);
		Assert.EndsWith("left out (high)", comps.Single(comp => comp.Outlier).SourceLabel);
	}

	[Fact]
	public void A_spread_without_extremes_keeps_every_price()
	{
		var comps = new[] { 20m, 25m, 30m, 35m, 40m, 45m }
			.Select(price => Comp("ebay", "Colonial Church", price))
			.ToList();

		var summary = PriceSummary.From(comps, new HashSet<string> { "ebay" });

		Assert.Equal(45m, summary.Estimate.High);
		Assert.DoesNotContain(comps, comp => comp.Outlier);
		Assert.DoesNotContain("Left out", summary.Note);
	}

	[Theory]
	[InlineData(new[] { 10, 500 }, false)]
	[InlineData(new[] { 10, 20, 61 }, true)]
	[InlineData(new[] { 10, 20, 59 }, false)]
	public void Small_sets_use_three_times_the_median(int[] prices, bool lastIsOutlier)
	{
		var cutoff = PriceSummary.HighCutoff(prices.Select(price => (decimal)price).ToList());

		Assert.Equal(lastIsOutlier, prices[^1] > cutoff);
	}

	static PriceComp Comp(string sourceId, string title, decimal price, bool sold = false) => new()
	{
		SourceId = sourceId,
		Source = PriceSources.Find(sourceId)!.Name,
		Title = title,
		Price = price,
		Sold = sold
	};
}
