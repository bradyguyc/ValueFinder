using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ValueFinder.Services;

public sealed record PriceLookupResult(IReadOnlyList<Models.PriceComp> Comps, string? Note);

public sealed class EbayPriceLookup
{
	const string ClientIdKey = "ebay.clientId";
	const string CertIdKey = "ebay.clientSecret";
	readonly HttpClient _http = new()
	{
		Timeout = TimeSpan.FromSeconds(30)
	};
	string? _token;
	DateTimeOffset _tokenExpires;

	public async Task<bool> HasCertIdAsync() =>
		!string.IsNullOrWhiteSpace(await SecureStorage.GetAsync(CertIdKey));

	public async Task<string> GetClientIdAsync() =>
		await SecureStorage.GetAsync(ClientIdKey) ?? string.Empty;

	public async Task SaveCredentialsAsync(string clientId, string? certId)
	{
		await SecureStorage.SetAsync(ClientIdKey, clientId.Trim());
		if (!string.IsNullOrWhiteSpace(certId))
		{
			await SecureStorage.SetAsync(CertIdKey, certId.Trim());
		}

		_token = null;
	}

	public async Task<PriceLookupResult> SearchAsync(string query, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(query))
		{
			return new PriceLookupResult([], "There is no search to price yet.");
		}

		var clientId = await SecureStorage.GetAsync(ClientIdKey);
		var certId = await SecureStorage.GetAsync(CertIdKey);
		if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(certId))
		{
			return new PriceLookupResult([], "Add an eBay App ID and Cert ID in Settings to fill in asking prices.");
		}

		try
		{
			var token = await TokenAsync(clientId, certId, cancellationToken);
			var url = "https://api.ebay.com/buy/browse/v1/item_summary/search?limit=20&q=" + Uri.EscapeDataString(query);
			using var request = new HttpRequestMessage(HttpMethod.Get, url);
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
			request.Headers.TryAddWithoutValidation("X-EBAY-C-MARKETPLACE-ID", "EBAY_US");
			request.Headers.UserAgent.ParseAdd("ValueFinder/1.0");
			using var response = await _http.SendAsync(request, cancellationToken);
			var body = await response.Content.ReadAsStringAsync(cancellationToken);
			if (!response.IsSuccessStatusCode)
			{
				return new PriceLookupResult([], "eBay did not return prices (" + (int)response.StatusCode + ").");
			}

			return new PriceLookupResult(Parse(body), null);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex)
		{
			return new PriceLookupResult([], "Price lookup failed. " + ex.Message);
		}
	}

	async Task<string> TokenAsync(string clientId, string certId, CancellationToken cancellationToken)
	{
		if (_token is not null && _tokenExpires > DateTimeOffset.UtcNow.AddMinutes(2))
		{
			return _token;
		}

		using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.ebay.com/identity/v1/oauth2/token");
		var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(clientId + ":" + certId));
		request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
		request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
		{
			["grant_type"] = "client_credentials",
			["scope"] = "https://api.ebay.com/oauth/api_scope"
		});
		using var response = await _http.SendAsync(request, cancellationToken);
		var body = await response.Content.ReadAsStringAsync(cancellationToken);
		if (!response.IsSuccessStatusCode)
		{
			throw new InvalidOperationException("eBay rejected the app ID. Check Settings.");
		}

		using var doc = JsonDocument.Parse(body);
		_token = doc.RootElement.GetProperty("access_token").GetString()
			?? throw new InvalidOperationException("eBay did not return an access token.");
		var seconds = doc.RootElement.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 7200;
		_tokenExpires = DateTimeOffset.UtcNow.AddSeconds(seconds);
		return _token;
	}

	static List<Models.PriceComp> Parse(string body)
	{
		var comps = new List<Models.PriceComp>();
		using var doc = JsonDocument.Parse(body);
		if (!doc.RootElement.TryGetProperty("itemSummaries", out var summaries) || summaries.ValueKind != JsonValueKind.Array)
		{
			return comps;
		}

		foreach (var item in summaries.EnumerateArray())
		{
			if (!item.TryGetProperty("price", out var priceElement))
			{
				continue;
			}

			var raw = priceElement.TryGetProperty("value", out var value) ? value.GetString() : null;
			if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var price))
			{
				continue;
			}

			comps.Add(new Models.PriceComp
			{
				Source = "eBay",
				Title = item.TryGetProperty("title", out var title) ? title.GetString() ?? string.Empty : string.Empty,
				Price = price,
				Currency = priceElement.TryGetProperty("currency", out var currency) ? currency.GetString() ?? "USD" : "USD",
				Url = item.TryGetProperty("itemWebUrl", out var url) ? url.GetString() ?? string.Empty : string.Empty,
				Condition = item.TryGetProperty("condition", out var condition) ? condition.GetString() ?? string.Empty : string.Empty
			});
		}

		return comps;
	}
}
