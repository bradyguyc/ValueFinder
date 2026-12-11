using System.Runtime.InteropServices;
using System.Text.Json;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed record SourceRecommendation(List<SourceChoice> Choices, string Reason, bool UsedModel);

/// <summary>Chooses price sites for a collection, asking Apple Intelligence first.</summary>
public sealed class SourcePlanner
{
	readonly CollectionStore _store;
	readonly SemaphoreSlim _gate = new(1, 1);

	public SourcePlanner(CollectionStore store)
	{
		_store = store;
	}

	/// <summary>Returns the collection's sites, recommending and saving them the first time.</summary>
	public async Task<IReadOnlyList<SourceChoice>> EnsureAsync(Guid collectionId, CancellationToken cancellationToken)
	{
		await _gate.WaitAsync(cancellationToken);
		try
		{
			var collection = _store.FindCollection(collectionId);
			if (collection is null)
			{
				return [];
			}

			if (collection.Sources.Count > 0)
			{
				return PriceSources.Normalize(collection.Sources);
			}

			var recommendation = await RecommendAsync(collection.Name, collection.Hint, cancellationToken);
			collection.Sources = recommendation.Choices;
			collection.SourcesReason = recommendation.Reason;
			_store.SaveCollection(collection);
			return recommendation.Choices;
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<SourceRecommendation> RecommendAsync(string name, string hint, CancellationToken cancellationToken)
	{
		var catalog = string.Join('\n', PriceSources.All.Select(source =>
			source.Id + ": " + source.Name + " (" + (source.CanRead ? "readable" : "sign-in") + ", "
			+ source.KindLabel.ToLowerInvariant() + ") - " + source.Description));
		var json = await Task.Run(() => RecommendNative(name, hint, catalog), cancellationToken);
		return Parse(json, hint);
	}

	internal static SourceRecommendation Parse(string? json, string hint)
	{
		var fallback = new SourceRecommendation(PriceSources.DefaultsFor(hint), PriceSources.DefaultReason(hint), false);
		if (string.IsNullOrWhiteSpace(json))
		{
			return fallback;
		}

		try
		{
			using var doc = JsonDocument.Parse(json);
			var root = doc.RootElement;
			if (root.TryGetProperty("error", out _))
			{
				return fallback;
			}

			var choices = PriceSources.FromRecommendation(Ids(root, "primary"), Ids(root, "alsoRead"), Ids(root, "links"), hint);
			if (!choices.Any(choice => choice.Primary))
			{
				return fallback;
			}

			var reason = root.TryGetProperty("reason", out var r) ? r.GetString() ?? string.Empty : string.Empty;
			return new SourceRecommendation(choices, string.IsNullOrWhiteSpace(reason) ? fallback.Reason : reason.Trim(), true);
		}
		catch (JsonException)
		{
			return fallback;
		}
	}

	static IEnumerable<string> Ids(JsonElement root, string name) =>
		root.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
			? array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
			: [];

	static string? RecommendNative(string collection, string hint, string catalog)
	{
#if IOS
		var pointer = vf_recommend_sources_json(collection, hint, catalog);
		if (pointer == IntPtr.Zero)
		{
			return null;
		}

		try
		{
			return Marshal.PtrToStringUTF8(pointer);
		}
		finally
		{
			vf_free(pointer);
		}
#else
		return null;
#endif
	}

#if IOS
	[DllImport("__Internal", EntryPoint = "vf_recommend_sources_json")]
	static extern IntPtr vf_recommend_sources_json(
		[MarshalAs(UnmanagedType.LPUTF8Str)] string collection,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string hint,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string catalog);

	[DllImport("__Internal", EntryPoint = "vf_free")]
	static extern void vf_free(IntPtr pointer);
#endif
}
