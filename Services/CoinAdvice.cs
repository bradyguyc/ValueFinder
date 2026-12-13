using System.Text.RegularExpressions;
using System.Text.Json;
using ValueFinder.Models;

namespace ValueFinder.Services;

/// <summary>
/// A short collector note for a coin or coin album. Dates come from text read off the photos.
/// Key dates come from a fixed list, and only when that series was named and that date was read.
/// The note does not state a price.
/// </summary>
public static class CoinAdvice
{
	public const string DoNotClean = "Do not clean the coins.";

	static readonly Regex DateToken = new(
		@"\b((?:18|19|20)\d{2})(?:\s*[-/]?\s*(CC|D|S|O|P))?\b",
		RegexOptions.IgnoreCase | RegexOptions.Compiled);

	static readonly Regex YearInNote = new(
		@"(?<!\d)((?:18|19|20)\d{2})(?!\d)",
		RegexOptions.Compiled);

	static readonly (string Series, string Date, string Name)[] Keys =
	[
		("lincoln", "1909-S", "1909-S Lincoln cent"),
		("lincoln", "1914-D", "1914-D Lincoln cent"),
		("lincoln", "1931-S", "1931-S Lincoln cent"),
		("mercury", "1916-D", "1916-D Mercury dime"),
		("mercury", "1921", "1921 Mercury dime"),
		("mercury", "1921-D", "1921-D Mercury dime"),
		("washington", "1932-D", "1932-D Washington quarter"),
		("washington", "1932-S", "1932-S Washington quarter"),
		("jefferson", "1939-D", "1939-D Jefferson nickel"),
		("jefferson", "1950-D", "1950-D Jefferson nickel"),
		("walking", "1921-D", "1921-D Walking Liberty half"),
		("walking", "1921-S", "1921-S Walking Liberty half"),
		("walking", "1938-D", "1938-D Walking Liberty half")
	];

	public static CoinFacts Read(ValuedItem item)
	{
		var blob = string.Join('\n', item.OcrText, item.Title, item.Maker, item.Edition, item.SearchQuery);
		var folder = CoinHints.FolderCatalogNumber(blob) ?? string.Empty;
		var series = SeriesName(blob) ?? string.Empty;
		var dates = VisibleDates(item.OcrText);
		var keys = MatchingKeys(series, dates);
		var silver = SilverEra(series, dates);
		var title = string.IsNullOrWhiteSpace(item.Title) ? string.Empty : item.Title.Trim();
		return new CoinFacts(title, folder, series, dates, keys, silver);
	}

	public static IReadOnlyList<string> VisibleDates(string text)
	{
		var found = new List<string>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return found;
		}

		foreach (Match match in DateToken.Matches(text))
		{
			var year = match.Groups[1].Value;
			var mint = match.Groups[2].Success ? match.Groups[2].Value.ToUpperInvariant() : string.Empty;
			var token = mint.Length == 0 ? year : year + "-" + mint;
			if (!found.Contains(token))
			{
				found.Add(token);
			}
		}

		return found;
	}

	public static string Fallback(CoinFacts facts)
	{
		var sentences = new List<string> { Opening(facts), DatesSentence(facts.Dates) };
		if (facts.Keys.Count > 0)
		{
			var names = string.Join(" and ", facts.Keys);
			var coin = facts.Keys.Count == 1 ? "that coin" : "those coins";
			sentences.Add($"{names} {(facts.Keys.Count == 1 ? "is a key date" : "are key dates")} for this series, so pull {coin} out and sell the rest of the album.");
		}
		else if (string.IsNullOrWhiteSpace(facts.FolderNumber))
		{
			sentences.Add("No key date from the list was read. Sell this coin on its own.");
		}
		else if (facts.SilverEra)
		{
			sentences.Add("No key date from the list was read. Sell the album whole. The visible dates are from the silver years of this series, and silver is only the floor.");
		}
		else
		{
			sentences.Add("No key date from the list was read. Sell the album whole.");
		}

		sentences.Add(DoNotClean);
		return string.Join(' ', sentences);
	}

	/// <summary>Keeps a model note that stays inside the facts. Otherwise uses <see cref="Fallback"/>.</summary>
	public static string Compose(string? modelNote, CoinFacts facts)
	{
		var fallback = Fallback(facts);
		if (string.IsNullOrWhiteSpace(modelNote))
		{
			return fallback;
		}

		var note = modelNote.Trim();
		if (note.Contains('$') || note.Contains("melt", StringComparison.OrdinalIgnoreCase) || note.Length > 800)
		{
			return fallback;
		}

		foreach (var key in facts.Keys)
		{
			var date = key.Split(' ')[0];
			if (!note.Contains(date, StringComparison.Ordinal))
			{
				return fallback;
			}
		}

		foreach (Match match in YearInNote.Matches(note))
		{
			var year = match.Groups[1].Value;
			if (!facts.Dates.Any(date => date.StartsWith(year, StringComparison.Ordinal)))
			{
				return fallback;
			}
		}

		if (!note.Contains("do not clean", StringComparison.OrdinalIgnoreCase))
		{
			note = note.TrimEnd() + " " + DoNotClean;
		}

		return note;
	}

	public static string? NoteFromModelJson(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}

		try
		{
			using var doc = JsonDocument.Parse(json);
			var root = doc.RootElement;
			if (root.TryGetProperty("error", out _))
			{
				return null;
			}

			return root.TryGetProperty("note", out var note) && note.ValueKind == JsonValueKind.String
				? note.GetString()
				: null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	static string Opening(CoinFacts facts)
	{
		if (!string.IsNullOrWhiteSpace(facts.Title))
		{
			return "This is a " + facts.Title.Trim() + ".";
		}

		if (!string.IsNullOrWhiteSpace(facts.FolderNumber))
		{
			return "This is Whitman folder " + facts.FolderNumber + ".";
		}

		return "The coin could not be named from the photos.";
	}

	static string DatesSentence(IReadOnlyList<string> dates)
	{
		if (dates.Count == 0)
		{
			return "No date or mint mark could be read, so nothing was filled in.";
		}

		var shown = dates.Take(8).ToList();
		var text = string.Join(", ", shown);
		if (dates.Count > shown.Count)
		{
			text += ", and " + (dates.Count - shown.Count) + " more";
		}

		return "Dates read from the photos: " + text + ".";
	}

	static List<string> MatchingKeys(string series, IReadOnlyList<string> dates)
	{
		if (string.IsNullOrEmpty(series) || dates.Count == 0)
		{
			return [];
		}

		var found = new List<string>();
		foreach (var key in Keys)
		{
			if (key.Series == series && dates.Contains(key.Date) && !found.Contains(key.Name))
			{
				found.Add(key.Name);
			}
		}

		return found;
	}

	static bool SilverEra(string series, IReadOnlyList<string> dates)
	{
		if (series is not ("washington" or "mercury" or "roosevelt" or "walking" or "franklin" or "barber"))
		{
			return false;
		}

		return dates.Any(date => int.TryParse(date.Length >= 4 ? date[..4] : date, out var year) && year <= 1964);
	}

	static string? SeriesName(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}

		var lower = text.ToLowerInvariant();
		var found = new HashSet<string>();
		if (lower.Contains("walking liberty"))
		{
			found.Add("walking");
		}

		if (lower.Contains("washington"))
		{
			found.Add("washington");
		}

		if (lower.Contains("mercury") || lower.Contains("winged liberty"))
		{
			found.Add("mercury");
		}

		if (lower.Contains("lincoln") || lower.Contains("wheat"))
		{
			found.Add("lincoln");
		}

		if (lower.Contains("jefferson"))
		{
			found.Add("jefferson");
		}

		if (lower.Contains("roosevelt"))
		{
			found.Add("roosevelt");
		}

		if (lower.Contains("franklin"))
		{
			found.Add("franklin");
		}

		if (lower.Contains("barber"))
		{
			found.Add("barber");
		}

		if (found.Count == 0 && lower.Contains("quarter"))
		{
			found.Add("washington");
		}

		return found.Count == 1 ? found.First() : null;
	}
}

public sealed record CoinFacts(
	string Title,
	string FolderNumber,
	string Series,
	IReadOnlyList<string> Dates,
	IReadOnlyList<string> Keys,
	bool SilverEra)
{
	public string Recommendation
	{
		get
		{
			if (Keys.Count > 0)
			{
				var names = string.Join(" and ", Keys);
				return "Pull " + names + " out and sell the rest of the album.";
			}

			if (string.IsNullOrWhiteSpace(FolderNumber))
			{
				return "Sell this coin on its own.";
			}

			if (SilverEra)
			{
				return "Sell the album whole. Silver is only the floor for the visible dates.";
			}

			return "Sell the album whole.";
		}
	}

	public string Prompt
	{
		get
		{
			var dates = Dates.Count == 0
				? "none"
				: string.Join(", ", Dates.Take(40)) + (Dates.Count > 40 ? ", and more that were read" : string.Empty);
			var keys = Keys.Count == 0 ? "none" : string.Join(", ", Keys);
			var series = string.IsNullOrWhiteSpace(Series) ? "unknown" : Series;
			var folder = string.IsNullOrWhiteSpace(FolderNumber) ? "none" : FolderNumber;
			return string.Join('\n',
				"Item: " + (string.IsNullOrWhiteSpace(Title) ? "unnamed" : Title),
				"Folder number: " + folder,
				"Series: " + series,
				"Dates read from the photos: " + dates,
				"Key dates among those: " + keys,
				"Silver-era dates visible: " + (SilverEra ? "yes" : "no"),
				"Recommendation to follow: " + Recommendation,
				"Write two to four sentences. Use only these facts. Do not state a dollar amount, a grade, or a melt value. Do not add a date that is not listed. Follow the recommendation.");
		}
	}
}
