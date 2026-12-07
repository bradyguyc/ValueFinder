namespace ValueFinder.Services;

public readonly record struct PriceEstimate(decimal? Low, decimal? High, decimal? Median)
{
	public static PriceEstimate From(IReadOnlyList<decimal> prices)
	{
		if (prices.Count == 0)
		{
			return new PriceEstimate(null, null, null);
		}

		var sorted = prices.OrderBy(price => price).ToArray();
		decimal median;
		if (sorted.Length % 2 == 1)
		{
			median = sorted[sorted.Length / 2];
		}
		else
		{
			var upper = sorted.Length / 2;
			median = (sorted[upper - 1] + sorted[upper]) / 2m;
		}

		return new PriceEstimate(sorted[0], sorted[^1], median);
	}
}
