using System.Text.Json;
using System.Text.RegularExpressions;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed record IdentityDraft(
	string Title,
	string Maker,
	string Year,
	string Edition,
	string SearchQuery,
	string Notes,
	bool UsedModel)
{
	public static IdentityDraft FromOcr(string collection, string hint, string ocr)
	{
		var lines = ocr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var title = PieceTitle(string.Empty, ocr, string.Empty, hint);
		if (string.IsNullOrWhiteSpace(title))
		{
			title = lines.FirstOrDefault(line => line.Length > 2) ?? string.Empty;
		}
		var query = BuildQuery(collection, hint, title);
		var notes = string.IsNullOrWhiteSpace(ocr)
			? "No text was visible in the photos."
			: "Read from the photo. Apple Intelligence did not name it.";
		return new IdentityDraft(title, string.Empty, string.Empty, string.Empty, query, notes, false);
	}

	/// <summary>Box text first, because a printed box label names the piece more reliably than the piece itself.</summary>
	public static string JoinText(string boxText, string itemText) => string.Join(
		'\n',
		new[] { boxText, itemText }.Select(text => text.Trim()).Where(text => text.Length > 0));

	public static IdentityDraft ParseModelJson(string json, string collection, string hint, string ocr)
	{
		var fallback = FromOcr(collection, hint, ocr);
		try
		{
			using var doc = JsonDocument.Parse(json);
			var root = doc.RootElement;
			if (root.TryGetProperty("error", out var error))
			{
				var message = error.GetString();
				if (!string.IsNullOrWhiteSpace(message))
				{
					return fallback with { Notes = message };
				}

				return fallback;
			}

			var title = Read(root, "title");
			var maker = Read(root, "maker");
			var year = Read(root, "year");
			var edition = Read(root, "edition");
			var search = Read(root, "searchQuery");
			var notes = Read(root, "notes");
			title = PieceTitle(string.IsNullOrWhiteSpace(title) ? fallback.Title : title, ocr, search, hint);
			if (string.IsNullOrWhiteSpace(title))
			{
				title = fallback.Title;
			}

			if (string.IsNullOrWhiteSpace(search) || !search.Contains(title, StringComparison.OrdinalIgnoreCase))
			{
				search = BuildQuery(collection, hint, string.Join(' ', new[] { maker, title, year }.Where(part => !string.IsNullOrWhiteSpace(part))));
			}

			return new IdentityDraft(
				title.Trim(),
				maker.Trim(),
				year.Trim(),
				edition.Trim(),
				Collapse(search),
				string.IsNullOrWhiteSpace(notes) ? fallback.Notes : notes.Trim(),
				true);
		}
		catch (JsonException)
		{
			return fallback;
		}
	}

	public static string HintFor(string name)
	{
		var key = name.Trim().ToLowerInvariant();
		if (key is "snowbabies" or "snowbaby")
		{
			return "snowbaby";
		}

		if (key is "coins" or "coin")
		{
			return "coin";
		}

		if (key is "department 56" or "department56" or "dept 56")
		{
			return "department56";
		}

		return "collectible";
	}

	/// <summary>
	/// The printed piece name, such as "A hug'll Make It Better", rather than "Snowbabies figurine".
	/// Coins are left unchanged so a folder can still be named from its catalog number.
	/// </summary>
	public static string PieceTitle(string title, string ocr, string search, string hint)
	{
		if (hint == "coin")
		{
			return title.Trim();
		}

		var cleaned = StripLeadingBrand(title);
		if (IsPieceLine(cleaned))
		{
			return cleaned;
		}

		foreach (var line in ocr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			var candidate = StripLeadingBrand(line);
			if (IsPieceLine(candidate))
			{
				return candidate;
			}
		}

		var fromSearch = StripTrailingId(StripLeadingBrand(search));
		return IsPieceLine(fromSearch) ? fromSearch : cleaned;
	}

	/// <summary>Rewrites a stored generic title when the photos or the search already contain the piece name.</summary>
	public static bool RepairTitle(ValuedItem item, string collection, string hint)
	{
		var title = PieceTitle(item.Title, item.OcrText, item.SearchQuery, hint);
		if (string.IsNullOrWhiteSpace(title) || title.Equals(item.Title.Trim(), StringComparison.Ordinal))
		{
			return false;
		}

		item.Title = title;
		if (string.IsNullOrWhiteSpace(item.SearchQuery) || !item.SearchQuery.Contains(title, StringComparison.OrdinalIgnoreCase))
		{
			item.SearchQuery = BuildQuery(collection, hint, string.Join(' ', new[] { item.Maker, title, item.Year }.Where(part => !string.IsNullOrWhiteSpace(part))));
		}

		return true;
	}

	static readonly Regex LeadingBrand = new(
		@"^(?:(?:department|dept\.?)\s*56|snowbabies|snowbaby|figurine|figure)\b[\s:,-]*",
		RegexOptions.IgnoreCase | RegexOptions.Compiled);

	static readonly Regex TrailingId = new(
		@"\s+(?:#?\d{4,7}(?:\s*-\s*\d)?|(?:19|20)\d{2})\s*$",
		RegexOptions.Compiled);

	static readonly Regex GenericWords = new(
		@"\b(department|dept|snowbabies|snowbaby|snow|babies|baby|figurine|figure|porcelain|bisque|village|piece|item|collectible|collectibles)\b",
		RegexOptions.IgnoreCase | RegexOptions.Compiled);

	static string StripLeadingBrand(string value)
	{
		var text = value.Trim().Trim('"', '\'', '“', '”');
		string previous;
		do
		{
			previous = text;
			text = LeadingBrand.Replace(text, string.Empty).Trim();
		}
		while (!string.Equals(text, previous, StringComparison.Ordinal) && text.Length > 0);

		return text;
	}

	static string StripTrailingId(string value)
	{
		var text = value.Trim();
		string previous;
		do
		{
			previous = text;
			text = TrailingId.Replace(text, string.Empty).Trim();
		}
		while (!string.Equals(text, previous, StringComparison.Ordinal) && text.Length > 0);

		return text;
	}

	static bool IsPieceLine(string text)
	{
		if (text.Length < 3 || text.Count(char.IsLetter) < 3)
		{
			return false;
		}

		if (Regex.IsMatch(text, @"^(made in\b.*|china|japan|philippines|taiwan|original box|retired|nib|mib)$", RegexOptions.IgnoreCase))
		{
			return false;
		}

		var rest = GenericWords.Replace(text, " ");
		rest = Regex.Replace(rest, @"\b56\b", " ");
		rest = Regex.Replace(rest, @"[^A-Za-z']+", " ").Trim();
		return rest.Length > 0;
	}

	static string BuildQuery(string collection, string hint, string title)
	{
		var parts = new List<string>();
		if (!string.IsNullOrWhiteSpace(collection))
		{
			parts.Add(collection.Trim());
		}

		if (!string.IsNullOrWhiteSpace(title))
		{
			parts.Add(title.Trim());
		}
		else if (hint == "coin")
		{
			parts.Add("coin");
		}

		return Collapse(string.Join(' ', parts));
	}

	static string Read(JsonElement root, string name)
	{
		return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString() ?? string.Empty
			: string.Empty;
	}

	static string Collapse(string value)
	{
		var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		var text = string.Join(' ', parts);
		return text.Length <= 120 ? text : text[..120].TrimEnd();
	}
}
