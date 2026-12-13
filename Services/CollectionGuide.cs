namespace ValueFinder.Services;

/// <summary>
/// What to tell the person taking photos, and what to tell the on-device model, for each kind of collection.
/// </summary>
public static class CollectionGuide
{
	public const int MaxAlbumPages = 6;

	public static bool UsesAlbumPages(string hint) => hint == "coin";

	public static bool PrefersBox(string hint) => hint is "snowbaby" or "department56";

	public static string ModelInstruction(string hint) => hint switch
	{
		"coin" =>
			"""
			The item may be one coin or a folder of coins, often a Whitman album. Photos after the first are more pages of that same album.
			If a catalog number such as No. 9031 is visible, the item is the album. Put that number in the edition and the search, and leave the year empty. A date in one slot does not name the album.
			Name the series, denomination, date range, mint marks, maker, and folder number only when they are visible. Leave a field empty when it is not. Do not invent a mint mark or a date.
			""",
		"snowbaby" =>
			"""
			The item is a Department 56 Snowbabies figurine. The title is the piece name printed on the box, base, or hang tag, such as A hug'll Make It Better. Do not use Snowbabies or Snowbabies figurine as the title.
			The maker is Department 56. Collectors search by item number, so put the Department 56 item number, such as 7905-0, in the edition and the search query when it is visible. The year is the copyright year printed with that number.
			Do not invent a name from the pose when the box text names the piece. Do not invent a year or item number.
			""",
		"department56" =>
			"""
			The item is a Department 56 village piece. The title is the piece name, such as Colonial Church, not Department 56 and not the village line.
			Prefer the village line, such as Dickens Village or Snow Village, in the search when it is printed.
			Put the Department 56 item number in the edition and the search query when it is visible.
			Do not invent a village line, a year, or an item number.
			""",
		_ =>
			"""
			The item is a collectible. Name it the way a seller would title a listing, using the maker, name, and year that are visible.
			Leave unknown fields empty. Do not invent a year or edition.
			"""
	};

	public static string CaptureMessage(string hint, bool albumPages, bool withBox, int pendingPages)
	{
		if (hint == "coin" && albumPages)
		{
			if (pendingPages <= 0)
			{
				return "Photograph each page of the coin book. Three pages is typical. Tap Done with this album when those pages are in. A loose coin can be one photo with Album pages off.";
			}

			if (pendingPages >= MaxAlbumPages)
			{
				return pendingPages + " pages saved. That is the limit for one album. Tap Done with this album.";
			}

			return "Page " + pendingPages + " saved. Photograph the next page, or tap Done with this album.";
		}

		if (withBox)
		{
			return hint switch
			{
				"snowbaby" => "Snowbabies: the first photo is the box, so the item number can be read. The second photo is the figurine.",
				"department56" => "Department 56: the first photo is the box, so the village and item number can be read. The second photo is the piece.",
				_ => "Box + item: the first photo is the box, so the exact name and number can be read off its label. The second photo is the item itself."
			};
		}

		return hint switch
		{
			"coin" => "One photo for a single coin. Turn on Album pages for a coin book.",
			"snowbaby" => "Each Snowbaby photo is saved and priced while you take the next one. Turn on Box + item when you have the box.",
			"department56" => "Each Department 56 photo is saved and priced while you take the next one. Turn on Box + item when you have the box.",
			_ => "Each photo is saved and priced while you take the next one."
		};
	}
}
