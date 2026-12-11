using System.Text.Json;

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
		var title = lines.FirstOrDefault(line => line.Length > 2) ?? string.Empty;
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
			if (string.IsNullOrWhiteSpace(title))
			{
				title = fallback.Title;
			}

			if (string.IsNullOrWhiteSpace(search))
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
