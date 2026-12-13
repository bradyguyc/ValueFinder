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
	public void A_generic_snowbaby_title_becomes_the_printed_piece_name()
	{
		var draft = IdentityDraft.ParseModelJson(
			"""{"title":"Snowbabies figurine","maker":"Department 56","year":"1994","edition":"7945-6","searchQuery":"Snowbabies figurine","notes":"The box is readable."}""",
			"Snowbabies",
			"snowbaby",
			"Department 56\nSnowbabies\nA hug'll Make It Better\n7945-6\n©1994");

		Assert.Equal("A hug'll Make It Better", draft.Title);
		Assert.Contains("A hug'll Make It Better", draft.SearchQuery);
		Assert.DoesNotContain("figurine", draft.Title);
	}

	[Fact]
	public void A_title_that_starts_with_the_brand_keeps_only_the_piece_name()
	{
		var draft = IdentityDraft.ParseModelJson(
			"""{"title":"Department 56 Snowbabies A hug'll Make It Better","maker":"Department 56","searchQuery":"Department 56 Snowbabies A hug'll Make It Better","notes":""}""",
			"Snowbabies",
			"snowbaby",
			"");

		Assert.Equal("A hug'll Make It Better", draft.Title);
	}

	[Fact]
	public void Collection_search_matches_a_name_a_number_or_a_code()
	{
		Assert.True(CollectionSearch.Matches("SB-014", "A hug'll Make It Better", "Department 56", "1994", "7945-6", "Snowbabies A hug'll Make It Better", "hug"));
		Assert.True(CollectionSearch.Matches("SB-014", "A hug'll Make It Better", "Department 56", "1994", "7945-6", "Snowbabies", "7945"));
		Assert.True(CollectionSearch.Matches("SB-014", "A hug'll Make It Better", "Department 56", "1994", "7945-6", "Snowbabies", "sb-014"));
		Assert.False(CollectionSearch.Matches("SB-014", "A hug'll Make It Better", "Department 56", "1994", "7945-6", "Snowbabies", "twinkle"));
		Assert.True(CollectionSearch.Matches("SB-014", "A hug'll Make It Better", "Department 56", "1994", "7945-6", "Snowbabies", "  "));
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

		var item = new ValuedItem { Title = "Colonial Church", Maker = "Department 56", SearchQuery = "Department 56 Snow Village Colonial Church" };

		var relevant = PriceSummary.Relevant(comps, ItemMatch.For(item, Collection("Department 56", "department56")));

		Assert.Equal([45m, 25m], relevant.Select(c => c.Price));
	}

	[Fact]
	public void Only_the_exact_item_matches_not_other_pieces_in_the_line()
	{
		var item = new ValuedItem
		{
			Title = "Snowbabies 'Twinkle Toes' Music Box",
			Maker = "Department 56",
			Year = "1993",
			Edition = "7905-0",
			SearchQuery = "Department 56 Snowbabies 'Twinkle Toes' Music Box 1993"
		};
		var match = ItemMatch.For(item, Collection("Snowbabies", "snowbaby"));

		Assert.True(match.Matches("Dept 56 Snowbabies TWINKLE TOES Music Box Have Yourself A Merry Little Christmas"));
		Assert.True(match.Matches("Snowbabies Music Box Gift Of Christmas, Twinkle Toes, Department 56"));
		Assert.True(match.Matches("Department 56 Snowbabies Musical #7905-0 boxed"));
		Assert.False(match.Matches("Department 56 Snowbabies \"O Christmas Tree\" Vintage Music Box Tested & Works"));
		Assert.False(match.Matches("Department 56 Snowbabies \"Catch A Falling Star\" Music Box"));
		Assert.False(match.Matches("Dept.56 Snowbabies 6005797 Twinkle Toes Bisque Porcelain Figurine"));
		Assert.False(match.Matches("Department 56 Snowbabies TWINKLE TOES 69706 Christmas Music Box Figurine 2003"));
	}

	[Fact]
	public void A_generic_name_matches_nothing()
	{
		var item = new ValuedItem { Title = "Department 56 Snowbabies figurine", Maker = "Department 56", Edition = "1305 IDC 1" };
		var match = ItemMatch.For(item, Collection("Snowbabies", "snowbaby"));

		Assert.False(match.CanMatch);
		Assert.False(match.Matches("DEPARTMENT 56 SNOWBABIES Porcelain Figurine I MADE THIS JUST FOR YOU - 1991"));
	}

	[Theory]
	[InlineData("00024\n1305\nIDC 1\n$25.00\nDepartment 56\n· 7905-0\n• 1980", "7905-0")]
	[InlineData("Snowbabies\nItem 56.69706", "56.69706")]
	[InlineData("00024\n1305\nIDC 1\n$25.00", null)]
	public void Printed_item_numbers_are_read_and_store_stickers_are_not(string text, string? expected)
	{
		Assert.Equal(expected, ItemMatch.PrintedNumber(text));
	}

	const string BoxBottom = "00024\n1305\nIDC 1\n$25.00\nMADET\n•Deporinent\n· 7905-0\n• 1980\nSnowbabies\nnce upon a time...";

	[Theory]
	[InlineData(BoxBottom, "1980")]
	[InlineData("Department 56\n#7905-0 ©1980", "1980")]
	[InlineData("Item 56.69706\n(c) 2003", "2003")]
	[InlineData("00024\n1305\n$25.00\n1980", null)]
	public void The_year_printed_with_the_item_number_is_read(string text, string? expected)
	{
		Assert.Equal(expected, ItemMatch.PrintedYear(text));
	}

	[Fact]
	public void A_printed_number_adds_a_search_by_number()
	{
		var item = new ValuedItem { Maker = "Department 56", Edition = "1305 IDC 1", OcrText = BoxBottom };

		Assert.Equal("Department 56 Snowbabies 7905-0", ItemMatch.NumberQuery(item, Collection("Snowbabies", "snowbaby")));
		Assert.Null(ItemMatch.NumberQuery(new ValuedItem { Edition = "1305 IDC 1" }, Collection("Snowbabies", "snowbaby")));
	}

	[Fact]
	public void The_box_number_and_year_pick_out_the_exact_piece()
	{
		var item = new ValuedItem
		{
			Title = "Twinkle Toes Music Box",
			Maker = "Department 56",
			Edition = "7905-0",
			OcrText = BoxBottom
		};
		var match = ItemMatch.For(item, Collection("Snowbabies", "snowbaby"));

		Assert.Equal("1980", match.Year);
		Assert.True(match.Matches("Department 56 Snowbabies 7905-0 Retired 1986"));
		Assert.True(match.Matches("Dept 56 Snowbabies TWINKLE TOES Music Box Have Yourself A Merry Little Christmas"));
		Assert.True(match.Matches("Snowbabies Twinkle Toes Music Box 1980 Department 56"));
		Assert.False(match.Matches("Department 56 Snowbabies Twinkle Toes Christmas Music Box 2003"));
		Assert.False(match.Matches("Department 56 Snowbabies 6005797 Twinkle Toes Music Box"));
	}

	[Fact]
	public void A_hash_read_as_an_eight_still_gives_the_item_number()
	{
		Assert.Equal("7943-6", ItemMatch.PrintedNumber("- 00024\n1305\n$25.00\n87943-6\n©1980"));
		Assert.Equal("1980", ItemMatch.PrintedYear("87943-6\n©1980"));
	}

	[Fact]
	public void A_corrected_item_number_and_year_win_over_the_photo_text()
	{
		var item = new ValuedItem
		{
			Title = "Department 56 Snowbabies figurine",
			Maker = "Department 56",
			Edition = "7945-6",
			Year = "1990",
			OcrText = BoxBottom
		};
		var collection = Collection("Snowbabies", "snowbaby");
		var match = ItemMatch.For(item, collection);

		Assert.Equal("Department 56 Snowbabies 7945-6", ItemMatch.NumberQuery(item, collection));
		Assert.Equal("1990", match.Year);
		Assert.True(match.Matches("Department 56 Snowbabies Read Me A Story #7945-6 Porcelain Figurine Dept 56"));
		Assert.True(match.Matches("Vtg Department 56 Snowbabies \"Read Me a Story\"#7945-6 Original Box 1990 Peguins"));
		Assert.False(match.Matches("Department 56 Snowbabies 7905-0 figurine"));
		Assert.False(match.Matches("Dept. 56 Snowbabies Lot 2 Look What I Can Do #6819-5 & 7945-6 Read Me A Story"));
	}

	[Fact]
	public void Whitman_folder_number_is_read_from_the_label()
	{
		Assert.Equal("9031", CoinHints.FolderCatalogNumber("No. 9031\n1946-S"));
	}

	[Fact]
	public void Coin_folder_gets_a_whitman_search_and_matches_listings()
	{
		var item = new ValuedItem
		{
			Title = "Coin",
			SearchQuery = "1946-S coin",
			Edition = "1946-S",
			Year = "1946",
			Maker = "Whitman Publishing",
			OcrText = "No. 9031\n1946-S\n1947-S"
		};
		CoinHints.Apply(item);
		var collection = Collection("Coins", "coin");
		var match = ItemMatch.For(item, collection);

		Assert.Equal("Whitman coin folder 9031", item.Title);
		Assert.Equal("Whitman 9031 coin folder", item.SearchQuery);
		Assert.True(match.CanMatch);
		Assert.True(match.Matches("Whitman Washington Quarter Coin Folder Album #9031"));
		Assert.False(match.Matches("1946-S Washington Quarter"));
	}

	[Fact]
	public void Folder_note_is_not_repeated_when_the_album_is_priced_again()
	{
		var item = new ValuedItem { Title = "Coin", OcrText = "No. 9031", Notes = "The cover is readable." };
		CoinHints.Apply(item);
		CoinHints.Apply(item);

		Assert.Equal(1, item.Notes.Split("folder album").Length - 1);
	}

	[Fact]
	public void Quarter_folder_note_pulls_a_key_date_that_was_read()
	{
		var item = new ValuedItem
		{
			Title = "Whitman quarter folder 9031",
			Edition = "9031",
			OcrText = "No. 9031\nWASHINGTON QUARTERS\n1932-D\n1946-S"
		};
		var facts = CoinAdvice.Read(item);
		var note = CoinAdvice.Compose(null, facts);

		Assert.Contains("1932-D", facts.Keys[0]);
		Assert.Contains("pull", note);
		Assert.Contains("1932-D", note);
		Assert.EndsWith("Do not clean the coins.", note);
		Assert.DoesNotContain("$", note);
	}

	[Fact]
	public void Common_silver_dates_sell_as_the_album()
	{
		var item = new ValuedItem
		{
			Title = "Whitman quarter folder 9031",
			Edition = "9031",
			OcrText = "No. 9031\nWASHINGTON QUARTERS\n1946-S\n1947"
		};
		var note = CoinAdvice.Fallback(CoinAdvice.Read(item));

		Assert.Contains("Sell the album whole", note);
		Assert.Contains("silver", note);
		Assert.DoesNotContain("1932", note);
		Assert.EndsWith("Do not clean the coins.", note);
	}

	[Fact]
	public void A_mercury_key_is_not_flagged_on_a_quarter_page()
	{
		var quarter = CoinAdvice.Read(new ValuedItem { OcrText = "WASHINGTON QUARTERS\n1916-D", Title = "Whitman quarter folder" });
		var mercury = CoinAdvice.Read(new ValuedItem { OcrText = "MERCURY DIMES\n1916-D", Title = "Whitman dime folder" });

		Assert.Empty(quarter.Keys);
		Assert.Contains("1916-D", mercury.Keys[0]);
	}

	[Fact]
	public void A_note_with_a_price_or_an_invented_date_is_replaced()
	{
		var facts = CoinAdvice.Read(new ValuedItem
		{
			Title = "Whitman quarter folder 9031",
			Edition = "9031",
			OcrText = "No. 9031\nWASHINGTON QUARTERS\n1932-D"
		});

		Assert.Equal(CoinAdvice.Fallback(facts), CoinAdvice.Compose("Worth about $40.", facts));
		Assert.Equal(CoinAdvice.Fallback(facts), CoinAdvice.Compose("This album includes 1909-S.", facts));

		var kept = CoinAdvice.Compose("This Washington quarter folder shows 1932-D. Pull that coin out and sell the rest of the album.", facts);
		Assert.Contains("1932-D", kept);
		Assert.Contains("Do not clean the coins.", kept);
		Assert.DoesNotContain("$", kept);
	}

	[Fact]
	public void Each_collection_has_its_own_instructions()
	{
		Assert.Contains("No. 9031", CollectionGuide.ModelInstruction("coin"));
		Assert.Contains("Album pages", CollectionGuide.CaptureMessage("coin", albumPages: true, withBox: false, pendingPages: 0));
		Assert.Contains("7905-0", CollectionGuide.ModelInstruction("snowbaby"));
		Assert.Contains("item number", CollectionGuide.CaptureMessage("snowbaby", albumPages: false, withBox: true, pendingPages: 0));
		Assert.Contains("Dickens Village", CollectionGuide.ModelInstruction("department56"));
		Assert.Contains("village", CollectionGuide.CaptureMessage("department56", albumPages: false, withBox: true, pendingPages: 0));
		Assert.Contains("Do not invent a year", CollectionGuide.ModelInstruction("collectible"));
	}

	[Fact]
	public void Coins_keep_the_year_in_the_exact_match()
	{
		var item = new ValuedItem { Title = "1921 Morgan Silver Dollar", SearchQuery = "1921 Morgan Silver Dollar" };
		var match = ItemMatch.For(item, Collection("Coins", "coin"));

		Assert.True(match.Matches("1921 Morgan Silver Dollar VF"));
		Assert.False(match.Matches("1889 Morgan Silver Dollar VF"));
	}

	[Theory]
	[InlineData("Snowbabies", "SB")]
	[InlineData("Coins", "CN")]
	[InlineData("Department 56", "D56")]
	[InlineData("Hallmark Ornaments", "HO")]
	[InlineData("Lego", "LEG")]
	public void Suggests_a_short_prefix_from_the_collection_name(string name, string expected)
	{
		Assert.Equal(expected, ItemCollection.SuggestPrefix(name));
	}

	[Fact]
	public void Formats_item_codes_with_a_padded_number()
	{
		Assert.Equal("SB-001", ItemCollection.FormatCode("sb", 1));
		Assert.Equal("SB-012", ItemCollection.FormatCode("SB!", 12));
		Assert.Equal("D56-100", ItemCollection.FormatCode("D56", 100));
		Assert.Equal("001", ItemCollection.FormatCode("  ", 1));
	}

	[Fact]
	public void Price_summary_shows_median_and_range_together()
	{
		var item = new ValuedItem { Median = 20m, Low = 12m, High = 30m };

		Assert.Equal("Median $20.00 · Range $12.00 – $30.00", item.PriceSummaryLabel);
	}

	[Fact]
	public void Price_summary_without_a_range_shows_median_only()
	{
		var item = new ValuedItem { Median = 59.99m };

		Assert.Equal("Median $59.99", item.PriceSummaryLabel);
	}

	static ItemCollection Collection(string name, string hint) => new() { Name = name, Hint = hint };

	[Fact]
	public void Summary_uses_primary_sites_for_the_range_and_median()
	{
		var comps = new List<PriceComp>
		{
			Comp("mercari-sold", "Colonial Church", 20, sold: true),
			Comp("mercari-sold", "Colonial Church", 40, sold: true)
		};

		var summary = PriceSummary.From(comps, new HashSet<string> { "mercari-sold" });

		Assert.True(summary.UsedPrimary);
		Assert.Equal(20m, summary.RangeEstimate.Low);
		Assert.Equal(40m, summary.RangeEstimate.High);
		Assert.Equal(30m, summary.MedianEstimate.Median);
		Assert.Contains("2 sold prices from Mercari sold", summary.Note);
		Assert.Contains("$20.00 to $40.00", summary.Note);
	}

	[Fact]
	public void Range_spans_every_exact_match_while_median_stays_on_primary_sites()
	{
		var comps = new List<PriceComp>
		{
			Comp("ebay", "Snowbaby exact", 2.99m),
			Comp("ebay", "Snowbaby exact", 12m),
			Comp("replacements", "Snowbaby exact", 59.99m)
		};

		var summary = PriceSummary.From(comps, new HashSet<string> { "replacements" });

		Assert.True(summary.UsedPrimary);
		Assert.Equal(59.99m, summary.MedianEstimate.Median);
		Assert.Equal(2.99m, summary.RangeEstimate.Low);
		Assert.Equal(59.99m, summary.RangeEstimate.High);
		Assert.Contains("across 3 exact matches", summary.Note);
	}

	[Fact]
	public void Summary_falls_back_to_every_site_when_no_primary_matched()
	{
		var comps = new List<PriceComp> { Comp("etsy", "Colonial Church", 50) };

		var summary = PriceSummary.From(comps, new HashSet<string> { "mercari-sold" });

		Assert.False(summary.UsedPrimary);
		Assert.Equal(50m, summary.MedianEstimate.Median);
		Assert.Contains("None of the primary sites matched for the median", summary.Note);
	}

	[Fact]
	public void Unusually_high_prices_are_left_out_of_the_range_and_median()
	{
		var comps = new[] { 12m, 15m, 18m, 20m, 22m, 25m, 30m, 1399m }
			.Select(price => Comp("ebay", "Snowbabies 7905-0", price))
			.ToList();

		var summary = PriceSummary.From(comps, new HashSet<string> { "ebay" });

		Assert.Equal(12m, summary.RangeEstimate.Low);
		Assert.Equal(30m, summary.RangeEstimate.High);
		Assert.Equal(20m, summary.MedianEstimate.Median);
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

		Assert.Equal(45m, summary.RangeEstimate.High);
		Assert.DoesNotContain(comps, comp => comp.Outlier);
		Assert.DoesNotContain("Left out", summary.Note);
	}

	[Fact]
	public void High_cutoff_keeps_a_high_dealer_price_when_only_three_matches_exist()
	{
		var cutoff = PriceSummary.HighCutoff([2.99m, 12m, 59.99m]);

		Assert.False(59.99m > cutoff);
	}

	[Theory]
	[InlineData(new[] { 10, 500 }, false)]
	[InlineData(new[] { 12, 15, 18, 20, 22, 25, 30, 1399 }, true)]
	public void High_cutoff_flags_only_extreme_highs(int[] prices, bool lastIsOutlier)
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
