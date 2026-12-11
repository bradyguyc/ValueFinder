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
	readonly PriceLookup _prices;
	readonly SourcePlanner _planner;
	readonly ILogger<ValuationWorker> _logger;
	readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();
	readonly ConcurrentDictionary<Guid, byte> _queued = new();
	readonly ConcurrentDictionary<Guid, bool> _identify = new();

	public ValuationWorker(
		CollectionStore store,
		ItemIdentifier identifier,
		PriceLookup prices,
		SourcePlanner planner,
		ILogger<ValuationWorker> logger)
	{
		_store = store;
		_identifier = identifier;
		_prices = prices;
		_planner = planner;
		_logger = logger;
	}

	int _started;

	public event Action<ValuedItem>? Updated;

	/// <summary>
	/// Starts reading the queue. MAUI does not run hosted services, so the app calls this once its
	/// window exists; the hidden price pages need a window to load in.
	/// </summary>
	public void EnsureStarted()
	{
		if (Interlocked.Exchange(ref _started, 1) == 0)
		{
			_ = StartAsync(CancellationToken.None);
		}
	}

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
			var boxPath = _store.BoxImagePath(item) is { } path && File.Exists(path) ? path : null;
			var boxObservation = boxPath is null
				? new PhotoObservation(string.Empty)
				: await _identifier.ReadPhotoAsync(boxPath, cancellationToken);
			var observation = await _identifier.ReadPhotoAsync(_store.ImagePath(item), cancellationToken);
			item.OcrText = IdentityDraft.JoinText(boxObservation.Text, observation.Text);
			var identity = await _identifier.IdentifyAsync(
				collection.Name,
				collection.Hint,
				_store.ImagePath(item),
				observation,
				boxPath,
				boxObservation,
				cancellationToken);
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
		var choices = await _planner.EnsureAsync(collection.Id, cancellationToken);
		var primaryIds = choices.Where(choice => choice.Enabled && choice.Primary).Select(choice => choice.SourceId).ToHashSet();
		var lookup = await _prices.SearchAsync(item.SearchQuery, choices, cancellationToken);
		var relevant = PriceSummary.Relevant(lookup.Comps, item.SearchQuery);
		var summary = PriceSummary.From(relevant, primaryIds);
		item.Comps = relevant
			.OrderBy(comp => comp.Outlier)
			.ThenByDescending(comp => primaryIds.Contains(comp.SourceId))
			.ThenBy(comp => comp.Price)
			.ToList();
		item.Low = summary.Estimate.Low;
		item.High = summary.Estimate.High;
		item.Median = summary.Estimate.Median;
		item.PriceNote = string.IsNullOrWhiteSpace(item.SearchQuery)
			? "There is no search to price yet. Add one and refresh prices."
			: !choices.Any(choice => choice.Enabled && PriceSources.Find(choice.SourceId) is { CanRead: true })
				? "No price sites are turned on for this collection. Choose some under Sites."
				: summary.Note;
		item.Status = ItemStatus.Ready;
		item.Currency = "USD";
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
		if (_store.SaveItem(item))
		{
			Updated?.Invoke(item);
		}
	}
}
