using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Services;

namespace ValueFinder.ViewModels;

public partial class CaptureViewModel : ObservableObject, IQueryAttributable
{
	readonly CollectionStore _store;
	readonly ValuationWorker _worker;
	Guid _collectionId;
	string _hint = "collectible";

	public CaptureViewModel(CollectionStore store, ValuationWorker worker)
	{
		_store = store;
		_worker = worker;
	}

	public ObservableCollection<ItemRow> Session { get; } = [];

	public ObservableCollection<PageShot> PendingPages { get; } = [];

	[ObservableProperty]
	string _title = "Add photos";

	[ObservableProperty]
	string _message = "Each photo is saved and priced while you take the next one.";

	[ObservableProperty]
	bool _showAlbumOption;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(TakeText))]
	[NotifyPropertyChangedFor(nameof(ChooseText))]
	[NotifyCanExecuteChangedFor(nameof(TakePhotoCommand))]
	[NotifyCanExecuteChangedFor(nameof(ChoosePhotosCommand))]
	bool _albumPages;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(TakeText))]
	[NotifyPropertyChangedFor(nameof(ChooseText))]
	bool _withBox;

	[ObservableProperty]
	bool _showFinishAlbum;

	[ObservableProperty]
	string _finishAlbumText = "Done with this album";

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(TakePhotoCommand))]
	[NotifyCanExecuteChangedFor(nameof(ChoosePhotosCommand))]
	[NotifyCanExecuteChangedFor(nameof(FinishAlbumCommand))]
	bool _isBusy;

	public string TakeText => AlbumPages
		? PendingPages.Count == 0 ? "Take first page" : "Take next page"
		: WithBox ? "Take box, then item" : "Take photo";

	public string ChooseText => AlbumPages
		? "Choose album pages"
		: WithBox ? "Choose box, then item" : "Choose photos";

	bool CanCapture() => !IsBusy && (!AlbumPages || PendingPages.Count < CollectionGuide.MaxAlbumPages);

	bool CanFinishAlbum() => !IsBusy && PendingPages.Count > 0;

	partial void OnAlbumPagesChanged(bool value)
	{
		if (!value && PendingPages.Count > 0)
		{
			AlbumPages = true;
			Message = "These pages are not queued yet. Tap Done with this album, or Done to leave them behind.";
			return;
		}

		if (value && WithBox)
		{
			WithBox = false;
		}

		if (!value)
		{
			DiscardPending();
		}
		else
		{
			UpdateAlbumChrome();
		}
	}

	partial void OnWithBoxChanged(bool value)
	{
		if (value && AlbumPages)
		{
			AlbumPages = false;
		}
		else
		{
			RefreshMessage();
		}
	}

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (!query.TryGetValue("collectionId", out var raw) || !Guid.TryParse($"{raw}", out var id))
		{
			return;
		}

		var changed = id != _collectionId;
		_collectionId = id;
		var collection = _store.FindCollection(id);
		Title = collection?.Name ?? "Add photos";
		_hint = collection?.Hint ?? "collectible";
		ShowAlbumOption = CollectionGuide.UsesAlbumPages(_hint);
		if (!changed)
		{
			RefreshMessage();
			return;
		}

		DiscardPending();
		if (ShowAlbumOption)
		{
			if (!AlbumPages)
			{
				AlbumPages = true;
			}
			else
			{
				RefreshMessage();
			}
		}
		else
		{
			if (AlbumPages)
			{
				AlbumPages = false;
			}

			WithBox = CollectionGuide.PrefersBox(_hint);
			RefreshMessage();
		}
	}

	public void Activate()
	{
		_worker.Updated -= OnUpdated;
		_worker.Updated += OnUpdated;
	}

	public void Deactivate() => _worker.Updated -= OnUpdated;

	[RelayCommand(CanExecute = nameof(CanCapture))]
	async Task TakePhotoAsync()
	{
		if (!await CameraReadyAsync())
		{
			return;
		}

		await RunAsync(async () =>
		{
			if (AlbumPages)
			{
				if (PendingPages.Count >= CollectionGuide.MaxAlbumPages)
				{
					RefreshMessage();
					return;
				}

				if (await CaptureAsync() is { } photo)
				{
					AddPending(await _store.SavePhotoAsync(photo));
				}

				return;
			}

			if (!WithBox)
			{
				if (await CaptureAsync() is { } photo)
				{
					Queue(await _store.SavePhotoAsync(photo));
				}

				return;
			}

			await QueuePairAsync(CaptureAsync, "Take box photo", "Take item photo");
		});
	}

	[RelayCommand(CanExecute = nameof(CanCapture))]
	async Task ChoosePhotosAsync()
	{
		await RunAsync(async () =>
		{
			if (AlbumPages)
			{
				var selected = await FilePicker.Default.PickMultipleAsync(new PickOptions
				{
					PickerTitle = "Choose album pages",
					FileTypes = FilePickerFileType.Images
				});
				var picked = selected?.ToList() ?? [];
				if (picked.Count == 0)
				{
					return;
				}

				var files = PendingPages.Select(page => page.FileName).ToList();
				PendingPages.Clear();
				foreach (var photo in picked)
				{
					if (files.Count >= CollectionGuide.MaxAlbumPages)
					{
						break;
					}

					files.Add(await _store.SavePhotoAsync(photo));
				}

				QueuePages(files);
				return;
			}

			if (!WithBox)
			{
				var photos = await FilePicker.Default.PickMultipleAsync(new PickOptions
				{
					PickerTitle = "Choose item photos",
					FileTypes = FilePickerFileType.Images
				});
				foreach (var photo in photos ?? [])
				{
					Queue(await _store.SavePhotoAsync(photo));
				}

				return;
			}

			await QueuePairAsync(PickOneAsync, "Choose box photo", "Choose item photo");
		});
	}

	[RelayCommand(CanExecute = nameof(CanFinishAlbum))]
	void FinishAlbum() => QueuePending();

	[RelayCommand]
	async Task DoneAsync()
	{
		if (PendingPages.Count > 0)
		{
			var count = PendingPages.Count == 1 ? "One page is not queued yet." : PendingPages.Count + " pages are not queued yet.";
			var queue = await Shell.Current.DisplayAlertAsync("This album has pages", count, "Queue album", "Discard");
			if (queue)
			{
				QueuePending();
			}
			else
			{
				DiscardPending();
			}
		}

		await Shell.Current.GoToAsync("..");
	}

	/// <summary>Asks for the box, then the item, and queues them as one item. Nothing is queued if either is skipped.</summary>
	async Task QueuePairAsync(Func<Task<FileResult?>> getPhoto, string boxAction, string itemAction)
	{
		if (!await Shell.Current.DisplayAlertAsync(
				"Photo 1 of 2: the box",
				"Start with the box. Show the label with the item name and number so it can be read.",
				boxAction,
				"Cancel")
			|| await getPhoto() is not { } boxPhoto)
		{
			return;
		}

		var boxFile = await _store.SavePhotoAsync(boxPhoto);
		if (!await Shell.Current.DisplayAlertAsync(
				"Photo 2 of 2: the item",
				"Now the item itself, out of the box.",
				itemAction,
				"Cancel")
			|| await getPhoto() is not { } itemPhoto)
		{
			_store.DeletePhoto(boxFile);
			Message = "Nothing was queued. Box + item needs both photos.";
			return;
		}

		Queue(await _store.SavePhotoAsync(itemPhoto), boxFile);
	}

	void AddPending(string fileName)
	{
		PendingPages.Add(new PageShot(fileName, Path.Combine(_store.ImageDirectory, fileName), PendingPages.Count + 1));
		UpdateAlbumChrome();
	}

	void QueuePending()
	{
		var files = PendingPages.Select(page => page.FileName).ToList();
		PendingPages.Clear();
		QueuePages(files);
	}

	void QueuePages(IReadOnlyList<string> files)
	{
		if (files.Count == 0 || _collectionId == Guid.Empty)
		{
			UpdateAlbumChrome();
			return;
		}

		var item = _store.AddItem(_collectionId, files[0], extraImageFileNames: files.Skip(1).ToList());
		Session.Insert(0, new ItemRow(item, _store));
		_worker.Enqueue(item.Id);
		Message = (files.Count == 1 ? "1 page" : files.Count + " pages")
			+ " queued as one album. Photograph the next book when you are ready.";
		UpdateAlbumChrome(refreshMessage: false);
	}

	void DiscardPending()
	{
		foreach (var page in PendingPages.ToList())
		{
			_store.DeletePhoto(page.FileName);
		}

		PendingPages.Clear();
		UpdateAlbumChrome();
	}

	void UpdateAlbumChrome(bool refreshMessage = true)
	{
		ShowFinishAlbum = PendingPages.Count > 0;
		FinishAlbumText = PendingPages.Count <= 1
			? "Done with this album"
			: "Done with this album (" + PendingPages.Count + " pages)";
		FinishAlbumCommand.NotifyCanExecuteChanged();
		TakePhotoCommand.NotifyCanExecuteChanged();
		ChoosePhotosCommand.NotifyCanExecuteChanged();
		OnPropertyChanged(nameof(TakeText));
		OnPropertyChanged(nameof(ChooseText));
		if (refreshMessage)
		{
			RefreshMessage();
		}
	}

	void RefreshMessage() => Message = CollectionGuide.CaptureMessage(_hint, AlbumPages, WithBox, PendingPages.Count);

	void Queue(string itemFile, string boxFile = "")
	{
		var item = _store.AddItem(_collectionId, itemFile, boxFile);
		Session.Insert(0, new ItemRow(item, _store));
		_worker.Enqueue(item.Id);
		Message = (Session.Count == 1 ? "1 item queued." : Session.Count + " items queued.")
			+ (WithBox ? " Start the next box when you are ready." : string.Empty);
	}

	async Task RunAsync(Func<Task> work)
	{
		if (_collectionId == Guid.Empty || IsBusy)
		{
			return;
		}

		try
		{
			IsBusy = true;
			await work();
		}
		catch (Exception ex)
		{
			Message = ex.Message;
		}
		finally
		{
			IsBusy = false;
		}
	}

	async Task<bool> CameraReadyAsync()
	{
		if (!MediaPicker.Default.IsCaptureSupported)
		{
			Message = "This device has no camera. Choose photos instead.";
			return false;
		}

		var status = await Permissions.CheckStatusAsync<Permissions.Camera>();
		if (status != PermissionStatus.Granted)
		{
			status = await Permissions.RequestAsync<Permissions.Camera>();
		}

		if (status != PermissionStatus.Granted)
		{
			Message = "Camera access is off. Allow it in Settings to photograph items.";
			return false;
		}

		return true;
	}

	static Task<FileResult?> CaptureAsync() => MediaPicker.Default.CapturePhotoAsync();

	static Task<FileResult?> PickOneAsync() => FilePicker.Default.PickAsync(new PickOptions
	{
		FileTypes = FilePickerFileType.Images
	});

	void OnUpdated(Models.ValuedItem item)
	{
		MainThread.BeginInvokeOnMainThread(() =>
		{
			var row = Session.FirstOrDefault(candidate => candidate.Id == item.Id);
			row?.Apply(item);
		});
	}
}

public sealed class PageShot
{
	public PageShot(string fileName, string imagePath, int number)
	{
		FileName = fileName;
		ImagePath = imagePath;
		Number = "Page " + number;
	}

	public string FileName { get; }

	public string ImagePath { get; }

	public string Number { get; }
}
