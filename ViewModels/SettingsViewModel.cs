using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Services;

namespace ValueFinder.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
	readonly EbayPriceLookup _ebay;

	public SettingsViewModel(EbayPriceLookup ebay)
	{
		_ebay = ebay;
	}

	[ObservableProperty]
	string _clientId = string.Empty;

	[ObservableProperty]
	string _certId = string.Empty;

	[ObservableProperty]
	string _certStatus = "No Cert ID saved.";

	[ObservableProperty]
	string _message = string.Empty;

	public async Task ActivateAsync()
	{
		ClientId = await _ebay.GetClientIdAsync();
		CertStatus = await _ebay.HasCertIdAsync()
			? "A Cert ID is saved. Enter a new one only to replace it."
			: "No Cert ID saved.";
	}

	[RelayCommand]
	async Task SaveAsync()
	{
		await _ebay.SaveCredentialsAsync(ClientId, CertId);
		CertId = string.Empty;
		CertStatus = await _ebay.HasCertIdAsync()
			? "A Cert ID is saved. Enter a new one only to replace it."
			: "No Cert ID saved.";
		Message = "Saved. New photos will use these eBay keys.";
	}
}
