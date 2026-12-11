using System.Globalization;
using System.Text.RegularExpressions;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed record PriceSummary(
	PriceEstimate Estimate,
	IReadOnlyList<PriceComp> Basis,
	bool UsedPrimary,
	string Note)
{
	static readonly CultureInfo Dollars = CultureInfo.GetCultureInfo("en-US");
	static readonly HashSet<string> Filler = ["the", "and", "with", "for", "from", "new", "vintage", "used", "box", "boxed"];
	static readonly Regex Lot = new(@"\b(lot|lots|bundle|collection of)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	/// <summary>
	/// Keeps listings whose titles share at least half of the search's words, so a search for one
	/// church does not average in every Department 56 building. Lots are dropped unless asked for.
	/// </summary>
	public static List<PriceComp> Relevant(IEnumerable<PriceComp> comps, string query)
	{
		var words = Words(query);
		var needed = (int)Math.Ceiling(words.Count / 2.0);
		var wantsLot = Lot.IsMatch(query);
		var seen = new HashSet<string>();
		var kept = new List<PriceComp>();
		foreach (var comp in comps)
		{
			if (comp.Price <= 0 || (!wantsLot && Lot.IsMatch(comp.Title)))
			{
				continue;
			}

			var titleWords = Words(comp.Title);
			if (words.Count > 0 && words.Count(titleWords.Contains) < needed)
			{
				continue;
			}

			if (seen.Add(comp.SourceId + "|" + comp.Title.ToLowerInvariant() + "|" + comp.Price))
			{
				kept.Add(comp);
			}
		}

		return kept;
	}

	/// <summary>
	/// The range and median come from primary sites. If none of them matched, every matched
	/// listing is used and the note says so. Unusually high prices are marked <see cref="PriceComp.Outlier"/>
	/// and left out of the range and median.
	/// </summary>
	public static PriceSummary From(IReadOnlyList<PriceComp> relevant, IReadOnlySet<string> primaryIds)
	{
		foreach (var comp in relevant)
		{
			comp.Outlier = false;
		}

		var primary = relevant.Where(comp => primaryIds.Contains(comp.SourceId)).ToList();
		var usedPrimary = primary.Count > 0;
		var candidates = usedPrimary ? primary : relevant.ToList();
		var cutoff = HighCutoff(candidates.Select(comp => comp.Price).ToList());
		var basis = new List<PriceComp>();
		var outliers = new List<PriceComp>();
		foreach (var comp in candidates)
		{
			(comp.Price > cutoff ? outliers : basis).Add(comp);
		}

		foreach (var comp in outliers)
		{
			comp.Outlier = true;
		}

		var estimate = PriceEstimate.From(basis.Select(comp => comp.Price).ToList());
		return new PriceSummary(estimate, basis, usedPrimary, Describe(estimate, basis, outliers, usedPrimary, primaryIds.Count > 0));
	}

	/// <summary>
	/// Prices above this are left out: the upper quartile plus 1.5 times the spread between quartiles
	/// (Tukey's fence). With three prices there are no useful quartiles, so anything over three times the
	/// median is left out instead. Fewer than three prices are all kept.
	/// </summary>
	internal static decimal HighCutoff(IReadOnlyList<decimal> prices)
	{
		if (prices.Count < 3)
		{
			return decimal.MaxValue;
		}

		var sorted = prices.OrderBy(price => price).ToArray();
		if (sorted.Length == 3)
		{
			return sorted[1] * 3m;
		}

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

	static string Describe(PriceEstimate estimate, IReadOnlyList<PriceComp> basis, IReadOnlyList<PriceComp> outliers, bool usedPrimary, bool hasPrimary)
	{
		if (estimate.Median is null)
		{
			return "No listings matched this search. Try editing the search and refreshing prices.";
		}

		var names = basis.Select(comp => comp.Source).Distinct().ToList();
		var sold = basis.Count(comp => comp.Sold);
		var kind = sold == basis.Count ? "sold" : sold == 0 ? "asking" : "sold and asking";
		var note = "Median of " + basis.Count + " " + kind + (basis.Count == 1 ? " price" : " prices")
			+ " from " + Join(names) + ". Range "
			+ estimate.Low!.Value.ToString("C", Dollars) + " to " + estimate.High!.Value.ToString("C", Dollars) + ".";
		if (outliers.Count > 0)
		{
			note += " Left out " + (outliers.Count == 1 ? "1 unusually high price" : outliers.Count + " unusually high prices")
				+ ", up to " + outliers.Max(comp => comp.Price).ToString("C", Dollars) + ".";
		}

		if (hasPrimary && !usedPrimary)
		{
			note += " None of the primary sites matched, so every site was used.";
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

	static HashSet<string> Words(string text) =>
		Regex.Matches(text.ToLowerInvariant(), "[a-z0-9]+")
			.Select(match => match.Value)
			.Where(word => (word.Length >= 3 || word.Any(char.IsDigit)) && !Filler.Contains(word))
			.ToHashSet();
}
