using System.Text.RegularExpressions;
using ValueFinder.Models;

namespace ValueFinder.Services;

/// <summary>
/// Whitman and similar folders show a catalog number such as No. 9031. The model often names the
/// folder after one date and mint mark on a slot instead of the album itself.
/// </summary>
public static class CoinHints
{
	static readonly Regex FolderNumber = new(@"\bno\.?\s*(\d{3,4})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	static readonly Regex GenericTitle = new(@"^(coin|untitled item|unknown)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static string? FolderCatalogNumber(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}

		var match = FolderNumber.Match(text);
		return match.Success ? match.Groups[1].Value : null;
	}

	public static bool Apply(ValuedItem item)
	{
		var blob = string.Join('\n', item.OcrText, item.Edition, item.Title, item.SearchQuery, item.Maker);
		var folder = FolderCatalogNumber(blob);
		if (folder is null)
		{
			return false;
		}

		var denomination = Denomination(blob);
		if (string.IsNullOrWhiteSpace(item.Maker) || item.Maker.Contains("Publishing", StringComparison.OrdinalIgnoreCase))
		{
			item.Maker = "Whitman";
		}

		if (GenericTitle.IsMatch(item.Title.Trim()))
		{
			item.Title = $"Whitman {denomination} folder {folder}";
		}

		item.SearchQuery = FolderSearchQuery(folder, blob);
		item.Edition = folder;
		item.Year = string.Empty;
		const string folderNote = "Priced as the Whitman folder album, not one coin from a slot.";
		if (!item.Notes.Contains("folder album", StringComparison.OrdinalIgnoreCase))
		{
			item.Notes = string.IsNullOrWhiteSpace(item.Notes)
				? folderNote
				: item.Notes.Trim() + " " + folderNote;
		}

		return true;
	}

	public static string FolderSearchQuery(string folder, string context) =>
		$"Whitman {folder} {Denomination(context)} folder";

	static string Denomination(string text)
	{
		var lower = text.ToLowerInvariant();
		if (lower.Contains("quarter"))
		{
			return "quarter";
		}

		if (lower.Contains("half"))
		{
			return "half dollar";
		}

		if (lower.Contains("dime"))
		{
			return "dime";
		}

		if (lower.Contains("nickel"))
		{
			return "nickel";
		}

		if (lower.Contains("penny") || lower.Contains("cent"))
		{
			return "cent";
		}

		return "coin";
	}
}