using Microsoft.Extensions.Logging;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed record PriceLookupResult(IReadOnlyList<PriceComp> Comps, IReadOnlyList<string> EmptySources);

public sealed class PriceLookup
{
	const int SitesAtOnce = 3;
	readonly WebPageReader _reader;
	readonly ILogger<PriceLookup> _logger;

	public PriceLookup(WebPageReader reader, ILogger<PriceLookup> logger)
	{
		_reader = reader;
		_logger = logger;
	}

	public async Task<PriceLookupResult> SearchAsync(
		string query,
		IReadOnlyList<SourceChoice> choices,
		CancellationToken cancellationToken)
	{
		var sources = choices
			.Where(choice => choice.Enabled)
			.Select(choice => PriceSources.Find(choice.SourceId))
			.Where(source => source is { CanRead: true })
			.Select(source => source!)
			.ToList();
		if (string.IsNullOrWhiteSpace(query) || sources.Count == 0)
		{
			return new PriceLookupResult([], []);
		}

		using var gate = new SemaphoreSlim(SitesAtOnce);
		var results = await Task.WhenAll(sources.Select(async source =>
		{
			await gate.WaitAsync(cancellationToken);
			try
			{
				var listings = await _reader.ReadAsync(source, query, cancellationToken);
				return (source, listings: listings);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "Reading {Source} failed", source.Name);
				return (source, listings: (IReadOnlyList<PageListing>)[]);
			}
			finally
			{
				gate.Release();
			}
		}));

		var comps = results
			.SelectMany(result => result.listings.Select(listing => new PriceComp
			{
				Source = result.source.Name,
				SourceId = result.source.Id,
				Sold = result.source.Kind == PriceKind.Sold,
				Title = listing.Title,
				Price = listing.Price,
				Currency = "USD",
				Url = listing.Url
			}))
			.ToList();
		var empty = results.Where(result => result.listings.Count == 0).Select(result => result.source.Name).ToList();
		return new PriceLookupResult(comps, empty);
	}
}
