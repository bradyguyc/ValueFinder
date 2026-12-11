using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ValueFinder.Services;

namespace ValueFinder.ViewModels;

public partial class CaptureViewModel : ObservableObject, IQueryAttributable
{
	const string SingleMessage = "Each photo is saved and priced while you take the next one.";
	const string BoxMessage = "Box + item: the first photo is the box, so the exact name and number can be read off its label. The second photo is the item itself.";

	readonly CollectionStore _store;
	readonly ValuationWorker _worker;
	Guid _collectionId;

	public CaptureViewModel(CollectionStore store, ValuationWorker worker)
	{
		_store = store;
		_worker = worker;
	}

	public ObservableCollection<ItemRow> Session { get; } = [];

	[ObservableProperty]
	string _title = "Add photos";

	[ObservableProperty]
	string _message = SingleMessage;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(TakeText))]
	[NotifyPropertyChangedFor(nameof(ChooseText))]
	bool _withBox;

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(TakePhotoCommand))]
	[NotifyCanExecuteChangedFor(nameof(ChoosePhotosCommand))]
	bool _isBusy;

	public string TakeText => WithBox ? "Take box, then item" : "Take photo";

	public string ChooseText => WithBox ? "Choose box, then item" : "Choose photos";

	bool CanCapture() => !IsBusy;

	partial void OnWithBoxChanged(bool value) => Message = value ? BoxMessage : SingleMessage;

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (query.TryGetValue("collectionId", out var raw) && Guid.TryParse($"{raw}", out var id))
		{
			_collectionId = id;
			Title = _store.FindCollection(id)?.Name ?? "Add photos";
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

	[RelayCommand]
	async Task DoneAsync()
	{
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
