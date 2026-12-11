using CommunityToolkit.Mvvm.ComponentModel;
using ValueFinder.Services;

namespace ValueFinder.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
	public IReadOnlyList<SiteRow> Sites { get; } = PriceSources.All
		.Select(source => new SiteRow(
			source.Name,
			source.CanRead ? source.KindLabel + ", read by the app" : "Opens as a link. " + source.KindLabel + " need a sign-in.",
			source.Description))
		.ToList();
}

public sealed record SiteRow(string Name, string Detail, string Description);
