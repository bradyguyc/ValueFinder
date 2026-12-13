using System.Globalization;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed record PriceSummary(
	PriceEstimate MedianEstimate,
	PriceEstimate RangeEstimate,
	IReadOnlyList<PriceComp> MedianBasis,
	bool UsedPrimary,
	string Note)
{
	static readonly CultureInfo Dollars = CultureInfo.GetCultureInfo("en-US");

	/// <summary>
	/// Keeps listings that are the exact item. The same listing often shows up on more than one site,
	/// such as an eBay listing repeated in Google Shopping, so each title and price is counted once.
	/// Google shortens titles, so only the start of the title is compared.
	/// </summary>
	public static List<PriceComp> Relevant(IEnumerable<PriceComp> comps, ItemMatch match)
	{
		var seen = new HashSet<string>();
		var kept = new List<PriceComp>();
		foreach (var comp in comps)
		{
			if (comp.Price <= 0 || !match.Matches(comp.Title))
			{
				continue;
			}

			var letters = new string(comp.Title.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
			if (seen.Add(letters[..Math.Min(letters.Length, 40)] + "|" + comp.Price))
			{
				kept.Add(comp);
			}
		}

		return kept;
	}

	/// <summary>
	/// The median comes from primary sites when any primary site matched an exact listing; otherwise
	/// every exact match is used. The low–high range always spans all exact matches (after unusually
	/// high prices are left out), so it matches the listings shown on the item page.
	/// </summary>
	public static PriceSummary From(IReadOnlyList<PriceComp> relevant, IReadOnlySet<string> primaryIds)
	{
		foreach (var comp in relevant)
		{
			comp.Outlier = false;
		}

		var cutoff = HighCutoff(relevant.Select(comp => comp.Price).ToList());
		var inRange = new List<PriceComp>();
		var outliers = new List<PriceComp>();
		foreach (var comp in relevant)
		{
			if (comp.Price > cutoff)
			{
				comp.Outlier = true;
				outliers.Add(comp);
			}
			else
			{
				inRange.Add(comp);
			}
		}

		var primaryInRange = inRange.Where(comp => primaryIds.Contains(comp.SourceId)).ToList();
		var usedPrimary = primaryInRange.Count > 0;
		var medianBasis = usedPrimary ? primaryInRange : inRange;
		var rangeEstimate = PriceEstimate.From(inRange.Select(comp => comp.Price).ToList());
		var medianEstimate = PriceEstimate.From(medianBasis.Select(comp => comp.Price).ToList());
		return new PriceSummary(
			medianEstimate,
			rangeEstimate,
			medianBasis,
			usedPrimary,
			Describe(medianEstimate, rangeEstimate, medianBasis, inRange, outliers, usedPrimary, primaryIds.Count > 0));
	}

	/// <summary>
	/// Prices above this are left out: the upper quartile plus 1.5 times the spread between quartiles
	/// (Tukey's fence). Fewer than three prices are all kept.
	/// </summary>
	internal static decimal HighCutoff(IReadOnlyList<decimal> prices)
	{
		if (prices.Count < 3)
		{
			return decimal.MaxValue;
		}

		var sorted = prices.OrderBy(price => price).ToArray();
		var q1 = Quantile(sorted, 0.25m);
		var q3 = Quantile(sorted, 0.75m);
		return q3 + 1.5m * (q3 - q1);
	}

	static decimal Quantile(decimal[] sorted, decimal p)
	{
		var position = p * (sorted.Length - 1);
		var lower = (int)Math.Floor(position);
		var upper = Math.Min(lower + 1, sorted.Length - 1);
		return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
	}

	static string Describe(
		PriceEstimate median,
		PriceEstimate range,
		IReadOnlyList<PriceComp> medianBasis,
		IReadOnlyList<PriceComp> rangeBasis,
		IReadOnlyList<PriceComp> outliers,
		bool usedPrimary,
		bool hasPrimary)
	{
		if (median.Median is null || range.Low is null || range.High is null)
		{
			return "No listings matched this exact item. Check the name and item number, then refresh prices.";
		}

		var names = medianBasis.Select(comp => comp.Source).Distinct().ToList();
		var sold = medianBasis.Count(comp => comp.Sold);
		var kind = sold == medianBasis.Count ? "sold" : sold == 0 ? "asking" : "sold and asking";
		var note = "Median of " + medianBasis.Count + " " + kind + (medianBasis.Count == 1 ? " price" : " prices")
			+ " from " + Join(names) + ". Range "
			+ range.Low.Value.ToString("C", Dollars) + " to " + range.High.Value.ToString("C", Dollars)
			+ " across " + rangeBasis.Count + " exact match" + (rangeBasis.Count == 1 ? "" : "es") + ".";
		if (outliers.Count > 0)
		{
			note += " Left out " + (outliers.Count == 1 ? "1 unusually high price" : outliers.Count + " unusually high prices")
				+ ", up to " + outliers.Max(comp => comp.Price).ToString("C", Dollars) + ".";
		}

		if (hasPrimary && !usedPrimary)
		{
			note += " None of the primary sites matched for the median, so every site was used.";
		}

		return note;
	}

	static string Join(IReadOnlyList<string> names) => names.Count switch
	{
		0 => "no sites",
		1 => names[0],
		2 => names[0] + " and " + names[1],
		_ => string.Join(", ", names.Take(names.Count - 1)) + ", and " + names[^1]
	};
}
