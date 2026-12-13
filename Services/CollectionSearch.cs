namespace ValueFinder.Services;

/// <summary>Type-ahead match for one item in a collection. Empty text matches everything.</summary>
public static class CollectionSearch
{
	public static bool Matches(string code, string title, string maker, string year, string edition, string searchQuery, string query)
	{
		if (string.IsNullOrWhiteSpace(query))
		{
			return true;
		}

		var haystack = string.Join('\n', code, title, maker, year, edition, searchQuery);
		return haystack.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
	}
}
