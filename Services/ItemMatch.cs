using System.Text.RegularExpressions;
using ValueFinder.Models;

namespace ValueFinder.Services;

/// <summary>
/// Decides whether a listing is the same item, not just the same line. A listing that shows the item's
/// number always matches, and one that shows a different item number never does. Otherwise every
/// distinctive word of the item's name must be in the listing title. Maker and line words such as
/// "Department 56" or "Snowbabies" do not count, because every listing in the collection has them.
/// </summary>
public sealed class ItemMatch
{
	static readonly Regex Token = new("[a-z0-9]+", RegexOptions.Compiled);
	static readonly Regex YearWord = new(@"^(1[89]|20)\d\d$", RegexOptions.Compiled);
	static readonly Regex Lot = new(@"\b(lot|lots|bundle|collection of)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	// Printed item numbers: 7945-6, 56.79456, #79456, or a bare 5 to 7 digit number like 6005797.
	// Text reading often turns the # in "#7945-6" into an 8, giving "87945-6".
	static readonly Regex DashNumber = new(@"(?<![\d.])8?(\d{4})\s?-\s?(\d)(?![\d.])", RegexOptions.Compiled);
	static readonly Regex DotNumber = new(@"(?<![\d.])56\.(\d{4,7})(?!\d)", RegexOptions.Compiled);
	static readonly Regex HashNumber = new(@"#\s?(\d{4,7})(?!\d)", RegexOptions.Compiled);
	static readonly Regex BareNumber = new(@"(?<![\d.,$#-])(\d{5,7})(?![\d.,-])", RegexOptions.Compiled);

	static readonly HashSet<string> Generic =
	[
		"the", "and", "with", "for", "from", "of", "a", "an", "in", "on", "to", "by",
		"department", "dept", "d56", "56", "snowbabies", "snowbaby", "snow", "babies", "baby",
		"village", "series", "collection", "collectible", "collectibles", "figurine", "figure", "porcelain", "bisque",
		"vintage", "retired", "new", "nib", "mib", "box", "boxed", "original", "orig", "mint", "rare", "excellent",
		"condition", "piece", "item", "coin"
	];

	static readonly Regex AnyYear = new(@"(?<!\d)((?:19|20)\d\d)(?!\d)", RegexOptions.Compiled);
	static readonly Regex YearAfterNumber = new(@"^[^\d]{0,12}?(?:©|\(c\)|c\b)?\s*((?:19|20)\d\d)(?!\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	readonly HashSet<string> _nameWords;
	readonly HashSet<string> _numbers;
	readonly string? _year;

	ItemMatch(HashSet<string> nameWords, HashSet<string> numbers, string? year, bool wantsLot)
	{
		_nameWords = nameWords;
		_numbers = numbers;
		_year = year;
		WantsLot = wantsLot;
	}

	/// <summary>The year printed with the item number on the box, used to tell versions of a piece apart.</summary>
	public string? Year => _year;

	public IReadOnlyCollection<string> NameWords => _nameWords;

	public IReadOnlyCollection<string> Numbers => _numbers;

	public bool WantsLot { get; }

	/// <summary>True when there is enough to recognize the exact item.</summary>
	public bool CanMatch => _nameWords.Count > 0 || _numbers.Count > 0;

	public static ItemMatch For(ValuedItem item, ItemCollection collection)
	{
		var folder = collection.Hint == "coin" ? CoinHints.FolderCatalogNumber(
			string.Join('\n', item.OcrText, item.Edition, item.Title, item.SearchQuery)) : null;

		var name = string.IsNullOrWhiteSpace(item.Title) ? item.SearchQuery : item.Title;
		if (folder is not null || GenericCoinTitle(name))
		{
			name = string.IsNullOrWhiteSpace(item.SearchQuery) ? name : item.SearchQuery;
		}

		var skip = new HashSet<string>(Generic);
		skip.UnionWith(Words(collection.Name));
		skip.UnionWith(Words(item.Maker));
		var keepYears = collection.Hint == "coin" && folder is null;
		var nameWords = Words(name)
			.Where(word => !skip.Contains(word) && (keepYears || !YearWord.IsMatch(word)))
			.Select(Stem)
			.ToHashSet();

		var numbers = NumbersIn(item.Edition, strict: false);
		if (numbers.Count == 0)
		{
			numbers = NumbersIn(item.OcrText, strict: true);
		}

		if (folder is not null)
		{
			numbers.Add(folder);
			nameWords.UnionWith(["whitman", "folder"]);
			if (name.Contains("quarter", StringComparison.OrdinalIgnoreCase))
			{
				nameWords.Add("quarter");
			}
		}

		string? year = null;
		if (folder is null)
		{
			year = PrintedNumber(item.Edition) is not null && YearWord.IsMatch(item.Year.Trim())
				? item.Year.Trim()
				: PrintedYear(item.OcrText);
		}

		return new ItemMatch(nameWords, numbers, year, Lot.IsMatch(item.SearchQuery));
	}

	static bool GenericCoinTitle(string title) =>
		string.IsNullOrWhiteSpace(title) || title.Trim().Equals("coin", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// A second search by the printed item number, such as "Department 56 Snowbabies 7905-0", which
	/// finds the exact piece even when sellers title it differently. Null when there is no printed number.
	/// </summary>
	public static string? NumberQuery(ValuedItem item, ItemCollection collection)
	{
		var blob = string.Join('\n', item.OcrText, item.Edition, item.Title, item.SearchQuery);
		if (collection.Hint == "coin" && CoinHints.FolderCatalogNumber(blob) is { } folder)
		{
			return CoinHints.FolderSearchQuery(folder, blob);
		}

		var number = PrintedNumber(item.Edition) ?? PrintedNumber(item.OcrText);
		if (number is null)
		{
			return null;
		}

		var parts = new List<string>();
		if (!string.IsNullOrWhiteSpace(item.Maker))
		{
			parts.Add(item.Maker.Trim());
		}

		if (!parts.Any(part => part.Contains(collection.Name, StringComparison.OrdinalIgnoreCase)))
		{
			parts.Add(collection.Name.Trim());
		}

		parts.Add(number);
		return string.Join(' ', parts);
	}

	public bool Matches(string listingTitle)
	{
		if (!WantsLot && Lot.IsMatch(listingTitle))
		{
			return false;
		}

		var listed = NumbersIn(listingTitle, strict: false);
		if (_numbers.Count > 0 && listed.Count > 0)
		{
			return listed.Overlaps(_numbers);
		}

		if (_nameWords.Count == 0)
		{
			return false;
		}

		if (_year is not null)
		{
			var years = AnyYear.Matches(listingTitle).Select(match => match.Groups[1].Value).ToHashSet();
			if (years.Count > 0 && !years.Contains(_year))
			{
				return false;
			}
		}

		var words = Words(listingTitle).Select(Stem).ToHashSet();
		return _nameWords.All(words.Contains);
	}

	/// <summary>The year printed just after the item number, such as "7905-0 ©1980".</summary>
	public static string? PrintedYear(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}

		foreach (var number in new[] { DashNumber.Match(text), DotNumber.Match(text) })
		{
			if (number.Success)
			{
				var after = YearAfterNumber.Match(text[(number.Index + number.Length)..]);
				if (after.Success)
				{
					return after.Groups[1].Value;
				}
			}
		}

		return null;
	}

	/// <summary>
	/// The maker's item number printed on a box, such as 7905-0 or 56.79050. Store stickers use bare
	/// numbers, so only marked formats count when reading photo text.
	/// </summary>
	public static string? PrintedNumber(string text)
	{
		var dash = DashNumber.Match(text);
		if (dash.Success)
		{
			return dash.Groups[1].Value + "-" + dash.Groups[2].Value;
		}

		var dot = DotNumber.Match(text);
		return dot.Success ? "56." + dot.Groups[1].Value : null;
	}

	internal static HashSet<string> NumbersIn(string text, bool strict)
	{
		var numbers = new HashSet<string>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return numbers;
		}

		foreach (Match match in DashNumber.Matches(text))
		{
			numbers.Add(match.Groups[1].Value + match.Groups[2].Value);
		}

		foreach (Match match in DotNumber.Matches(text))
		{
			numbers.Add(match.Groups[1].Value);
		}

		if (!strict)
		{
			foreach (Match match in HashNumber.Matches(text))
			{
				numbers.Add(match.Groups[1].Value);
			}

			foreach (Match match in BareNumber.Matches(text))
			{
				numbers.Add(match.Groups[1].Value);
			}
		}

		return numbers;
	}

	static IEnumerable<string> Words(string text) =>
		string.IsNullOrWhiteSpace(text)
			? []
			: Token.Matches(text.ToLowerInvariant()).Select(match => match.Value);

	static string Stem(string word) =>
		word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss") ? word[..^1] : word;
}
