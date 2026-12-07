using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed class ValuationWorker : BackgroundService
{
	readonly CollectionStore _store;
	readonly ItemIdentifier _identifier;
	readonly EbayPriceLookup _prices;
	readonly ILogger<ValuationWorker> _logger;
	readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();
	readonly ConcurrentDictionary<Guid, byte> _queued = new();
	readonly ConcurrentDictionary<Guid, bool> _identify = new();

	public ValuationWorker(
		CollectionStore store,
		ItemIdentifier identifier,
		EbayPriceLookup prices,
		ILogger<ValuationWorker> logger)
	{
		_store = store;
		_identifier = identifier;
		_prices = prices;
		_logger = logger;
	}

	public event Action<ValuedItem>? Updated;

	public void Enqueue(Guid id, bool identify = true)
	{
		_identify.AddOrUpdate(id, identify, (_, previous) => previous || identify);
		if (_queued.TryAdd(id, 0))
		{
			_channel.Writer.TryWrite(id);
		}
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		foreach (var item in _store.Working())
		{
			Enqueue(item.Id);
		}

		await foreach (var id in _channel.Reader.ReadAllAsync(stoppingToken))
		{
			_queued.TryRemove(id, out _);
			_identify.TryRemove(id, out var identify);
			try
			{
				using (BackgroundLease.Acquire())
				{
					await ProcessAsync(id, identify, stoppingToken);
				}
			}
			catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Pricing {ItemId} failed", id);
				Fail(id, ex.Message);
			}
		}
	}

	async Task ProcessAsync(Guid id, bool identify, CancellationToken cancellationToken)
	{
		var item = _store.Find(id);
		var collection = item is null ? null : _store.FindCollection(item.CollectionId);
		if (item is null || collection is null)
		{
			return;
		}

		if (!File.Exists(_store.ImagePath(item)))
		{
			Fail(id, "The photo is missing.");
			return;
		}

		if (identify)
		{
			item.Status = ItemStatus.Identifying;
			item.Error = null;
			Publish(item);
			var observation = await _identifier.ReadPhotoAsync(_store.ImagePath(item), cancellationToken);
			item.OcrText = observation.Text;
			var identity = await _identifier.IdentifyAsync(collection.Name, collection.Hint, _store.ImagePath(item), observation, cancellationToken);
			item.Title = identity.Title;
			item.Maker = identity.Maker;
			item.Year = identity.Year;
			item.Edition = identity.Edition;
			item.SearchQuery = identity.SearchQuery;
			item.Notes = identity.Notes;
		}

		item.Status = ItemStatus.Pricing;
		item.Error = null;
		Publish(item);
		var lookup = await _prices.SearchAsync(item.SearchQuery, cancellationToken);
		var estimate = PriceEstimate.From(lookup.Comps.Select(comp => comp.Price).ToList());
		item.Comps = lookup.Comps.ToList();
		item.Low = estimate.Low;
		item.High = estimate.High;
		item.Median = estimate.Median;
		item.PriceNote = lookup.Comps.Count == 0
			? lookup.Note ?? "No current eBay asking prices matched this search."
			: "Median of " + lookup.Comps.Count + " current eBay asking prices. Sold listings are linked separately.";
		item.Status = ItemStatus.Ready;
		item.Currency = lookup.Comps.FirstOrDefault()?.Currency ?? "USD";
		Publish(item);
	}

	void Fail(Guid id, string message)
	{
		var item = _store.Find(id);
		if (item is null)
		{
			return;
		}

		item.Status = ItemStatus.Failed;
		item.Error = message;
		Publish(item);
	}

	void Publish(ValuedItem item)
	{
		_store.SaveItem(item);
		Updated?.Invoke(item);
	}
}
