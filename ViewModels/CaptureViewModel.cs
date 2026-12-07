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

	public CaptureViewModel(CollectionStore store, ValuationWorker worker)
	{
		_store = store;
		_worker = worker;
	}

	public ObservableCollection<ItemRow> Session { get; } = [];

	[ObservableProperty]
	string _title = "Add photos";

	[ObservableProperty]
	string _message = "Each photo is saved and priced while you take the next one.";

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(TakePhotoCommand))]
	[NotifyCanExecuteChangedFor(nameof(ChoosePhotosCommand))]
	bool _isBusy;

	bool CanCapture() => !IsBusy;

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
		if (!MediaPicker.Default.IsCaptureSupported)
		{
			Message = "This device has no camera. Choose photos instead.";
			return;
		}

		var status = await Permissions.CheckStatusAsync<Permissions.Camera>();
		if (status != PermissionStatus.Granted)
		{
			status = await Permissions.RequestAsync<Permissions.Camera>();
		}

		if (status != PermissionStatus.Granted)
		{
			Message = "Camera access is off. Allow it in Settings to photograph items.";
			return;
		}

		FileResult? photo;
		try
		{
			photo = await MediaPicker.Default.CapturePhotoAsync();
		}
		catch (Exception ex)
		{
			Message = ex.Message;
			return;
		}

		if (photo is not null)
		{
			await EnqueueAsync(photo);
		}
	}

	[RelayCommand(CanExecute = nameof(CanCapture))]
	async Task ChoosePhotosAsync()
	{
		IEnumerable<FileResult>? photos;
		try
		{
			photos = await FilePicker.Default.PickMultipleAsync(new PickOptions
			{
				PickerTitle = "Choose item photos",
				FileTypes = FilePickerFileType.Images
			});
		}
		catch (Exception ex)
		{
			Message = ex.Message;
			return;
		}

		if (photos is null)
		{
			return;
		}

		foreach (var photo in photos)
		{
			await EnqueueAsync(photo);
		}
	}

	[RelayCommand]
	async Task DoneAsync()
	{
		await Shell.Current.GoToAsync("..");
	}

	async Task EnqueueAsync(FileResult photo)
	{
		if (_collectionId == Guid.Empty || IsBusy)
		{
			return;
		}

		try
		{
			IsBusy = true;
			var fileName = await _store.SavePhotoAsync(photo);
			var item = _store.AddItem(_collectionId, fileName);
			Session.Insert(0, new ItemRow(item, _store.ImagePath(item)));
			_worker.Enqueue(item.Id);
			Message = Session.Count == 1
				? "1 photo queued."
				: Session.Count + " photos queued.";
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

	void OnUpdated(Models.ValuedItem item)
	{
		MainThread.BeginInvokeOnMainThread(() =>
		{
			var row = Session.FirstOrDefault(candidate => candidate.Id == item.Id);
			row?.Apply(item);
		});
	}
}
