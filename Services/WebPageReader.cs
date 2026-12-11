using System.Text.Json;

namespace ValueFinder.Services;

public sealed record PageListing(string Title, decimal Price, string Url);

/// <summary>
/// Loads a search page in a hidden WebKit view, the same engine as Safari, and runs
/// price-reader.js until the listings stop changing. Plain HTTP requests are refused by these sites.
/// The view sits invisibly in the app window because WebKit stops loading views that are not in one.
/// </summary>
public sealed class WebPageReader
{
	static readonly TimeSpan FirstRead = TimeSpan.FromSeconds(2);
	static readonly TimeSpan Interval = TimeSpan.FromSeconds(1.5);
	static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);
	string? _script;

	public async Task<IReadOnlyList<PageListing>> ReadAsync(PriceSource source, string query, CancellationToken cancellationToken)
	{
		var script = await ScriptAsync();
		var config = JsonSerializer.Serialize(new { card = source.Card, price = source.Price, title = source.Title, cardText = source.CardText });
		return await ReadPlatformAsync(source.SearchUrl(query), "window.__vfConfig=" + config + ";\n" + script, cancellationToken);
	}

	async Task<string> ScriptAsync()
	{
		if (_script is null)
		{
			await using var stream = await FileSystem.OpenAppPackageFileAsync("price-reader.js");
			using var reader = new StreamReader(stream);
			_script = await reader.ReadToEndAsync();
		}

		return _script;
	}

	internal static IReadOnlyList<PageListing> Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return [];
		}

		try
		{
			using var doc = JsonDocument.Parse(json);
			if (doc.RootElement.ValueKind != JsonValueKind.Array)
			{
				return [];
			}

			var listings = new List<PageListing>();
			foreach (var item in doc.RootElement.EnumerateArray())
			{
				var title = item.TryGetProperty("title", out var t) ? t.GetString() ?? string.Empty : string.Empty;
				var url = item.TryGetProperty("url", out var u) ? u.GetString() ?? string.Empty : string.Empty;
				if (item.TryGetProperty("price", out var p) && p.TryGetDecimal(out var price) && price > 0 && title.Length > 0)
				{
					listings.Add(new PageListing(title, price, url));
				}
			}

			return listings;
		}
		catch (JsonException)
		{
			return [];
		}
	}

#if IOS || MACCATALYST
	static async Task<IReadOnlyList<PageListing>> ReadPlatformAsync(string url, string script, CancellationToken cancellationToken)
	{
		var web = await MainThread.InvokeOnMainThreadAsync(() =>
		{
			var configuration = new WebKit.WKWebViewConfiguration
			{
				ApplicationNameForUserAgent = "Version/27.0 Mobile/15E148 Safari/604.1"
			};
			var view = new WebKit.WKWebView(new CoreGraphics.CGRect(0, 0, 390, 844), configuration)
			{
				Alpha = 0.01f,
				UserInteractionEnabled = false
			};
			HostWindow()?.InsertSubview(view, 0);
			view.LoadRequest(new Foundation.NSUrlRequest(new Foundation.NSUrl(url)));
			return view;
		});

		try
		{
			IReadOnlyList<PageListing> best = [];
			var started = DateTime.UtcNow;
			await Task.Delay(FirstRead, cancellationToken);
			while (DateTime.UtcNow - started < Limit)
			{
				var json = await MainThread.InvokeOnMainThreadAsync(async () =>
				{
					try
					{
						var result = await web.EvaluateJavaScriptAsync(script);
						return result?.ToString();
					}
					catch (Foundation.NSErrorException)
					{
						return null;
					}
				});

				var listings = Parse(json);
				if (listings.Count > 0 && listings.Count == best.Count)
				{
					return listings;
				}

				if (listings.Count >= best.Count)
				{
					best = listings;
				}

				await Task.Delay(Interval, cancellationToken);
			}

			return best;
		}
		finally
		{
			await MainThread.InvokeOnMainThreadAsync(() =>
			{
				web.StopLoading();
				web.RemoveFromSuperview();
				web.Dispose();
			});
		}
	}

	static UIKit.UIWindow? HostWindow() => UIKit.UIApplication.SharedApplication.ConnectedScenes
		.OfType<UIKit.UIWindowScene>()
		.SelectMany(scene => scene.Windows)
		.OrderByDescending(window => window.IsKeyWindow)
		.FirstOrDefault();
#else
	static Task<IReadOnlyList<PageListing>> ReadPlatformAsync(string url, string script, CancellationToken cancellationToken) =>
		Task.FromResult<IReadOnlyList<PageListing>>([]);
#endif
}
