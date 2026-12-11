using System.Text.Json;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed class CollectionStore
{
	static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
	};

	readonly Lock _gate = new();
	readonly string _root;
	readonly string _collectionsPath;
	readonly string _itemsPath;
	List<ItemCollection> _collections = [];
	List<ValuedItem> _items = [];

	public CollectionStore()
		: this(Path.Combine(FileSystem.AppDataDirectory, "valuefinder"))
	{
	}

	public CollectionStore(string root)
	{
		_root = root;
		_collectionsPath = Path.Combine(root, "collections.json");
		_itemsPath = Path.Combine(root, "items.json");
		ImageDirectory = Path.Combine(root, "images");
		Directory.CreateDirectory(ImageDirectory);
		Load();
		Seed();
	}

	public string ImageDirectory { get; }

	public event Action? Changed;

	public IReadOnlyList<ItemCollection> Collections
	{
		get
		{
			lock (_gate)
			{
				return _collections.ToList();
			}
		}
	}

	public IReadOnlyList<ValuedItem> Items
	{
		get
		{
			lock (_gate)
			{
				return _items.ToList();
			}
		}
	}

	public string ImagePath(ValuedItem item) => Path.Combine(ImageDirectory, item.ImageFileName);

	public string? BoxImagePath(ValuedItem item) =>
		item.HasBox ? Path.Combine(ImageDirectory, item.BoxImageFileName) : null;

	public ItemCollection AddCollection(string name)
	{
		var collection = new ItemCollection
		{
			Name = name.Trim(),
			Hint = IdentityDraft.HintFor(name)
		};
		lock (_gate)
		{
			_collections.Add(collection);
			WriteUnlocked();
		}

		Changed?.Invoke();
		return collection;
	}

	public void SaveCollection(ItemCollection collection)
	{
		lock (_gate)
		{
			var index = _collections.FindIndex(candidate => candidate.Id == collection.Id);
			if (index < 0)
			{
				return;
			}

			_collections[index] = collection;
			WriteUnlocked();
		}

		Changed?.Invoke();
	}

	public void DeleteCollection(Guid id)
	{
		List<ValuedItem> removed;
		lock (_gate)
		{
			_collections.RemoveAll(collection => collection.Id == id);
			removed = _items.Where(item => item.CollectionId == id).ToList();
			_items.RemoveAll(item => item.CollectionId == id);
			WriteUnlocked();
		}

		DeleteImages(removed);
		Changed?.Invoke();
	}

	public ValuedItem AddItem(Guid collectionId, string imageFileName, string boxImageFileName = "")
	{
		var item = new ValuedItem
		{
			CollectionId = collectionId,
			ImageFileName = imageFileName,
			BoxImageFileName = boxImageFileName,
			Status = ItemStatus.Queued
		};
		lock (_gate)
		{
			_items.Add(item);
			WriteUnlocked();
		}

		Changed?.Invoke();
		return item;
	}

	/// <summary>Saves an item that is still in the store. Returns false when it was deleted, so it is not brought back.</summary>
	public bool SaveItem(ValuedItem item)
	{
		item.UpdatedAt = DateTimeOffset.Now;
		lock (_gate)
		{
			if (!_items.Any(candidate => candidate.Id == item.Id))
			{
				return false;
			}

			WriteUnlocked();
		}

		Changed?.Invoke();
		return true;
	}

	public void DeleteItem(Guid id)
	{
		ValuedItem? removed;
		lock (_gate)
		{
			removed = _items.FirstOrDefault(item => item.Id == id);
			_items.RemoveAll(item => item.Id == id);
			WriteUnlocked();
		}

		if (removed is not null)
		{
			DeleteImages([removed]);
		}

		Changed?.Invoke();
	}

	public ValuedItem? Find(Guid id)
	{
		lock (_gate)
		{
			return _items.FirstOrDefault(item => item.Id == id);
		}
	}

	public ItemCollection? FindCollection(Guid id)
	{
		lock (_gate)
		{
			return _collections.FirstOrDefault(collection => collection.Id == id);
		}
	}

	public IReadOnlyList<ValuedItem> ItemsIn(Guid collectionId)
	{
		lock (_gate)
		{
			return _items.Where(item => item.CollectionId == collectionId)
				.OrderByDescending(item => item.CreatedAt)
				.ToList();
		}
	}

	public IReadOnlyList<ValuedItem> Working()
	{
		lock (_gate)
		{
			return _items.Where(item => item.IsWorking)
				.OrderBy(item => item.CreatedAt)
				.ToList();
		}
	}

	public async Task<string> SavePhotoAsync(FileResult file)
	{
		Directory.CreateDirectory(ImageDirectory);
		var extension = Path.GetExtension(file.FileName);
		if (string.IsNullOrWhiteSpace(extension) || extension.Length > 8)
		{
			extension = ".jpg";
		}

		var fileName = Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();
		var path = Path.Combine(ImageDirectory, fileName);
		await using var source = await file.OpenReadAsync();
		await using var destination = File.Create(path);
		await source.CopyToAsync(destination);
		return fileName;
	}

	public void DeletePhoto(string fileName)
	{
		var path = Path.Combine(ImageDirectory, Path.GetFileName(fileName));
		if (File.Exists(path))
		{
			File.Delete(path);
		}
	}

	void Load()
	{
		lock (_gate)
		{
			_collections = Read<List<ItemCollection>>(_collectionsPath) ?? [];
			_items = Read<List<ValuedItem>>(_itemsPath) ?? [];
		}
	}

	void Seed()
	{
		var marker = Path.Combine(_root, ".seeded");
		lock (_gate)
		{
			if (File.Exists(marker))
			{
				return;
			}

			if (_collections.Count == 0)
			{
				foreach (var name in new[] { "Snowbabies", "Coins", "Department 56" })
				{
					_collections.Add(new ItemCollection
					{
						Name = name,
						Hint = IdentityDraft.HintFor(name)
					});
				}

				WriteUnlocked();
			}

			File.WriteAllText(marker, "1");
		}
	}

	void WriteUnlocked()
	{
		Directory.CreateDirectory(_root);
		File.WriteAllText(_collectionsPath, JsonSerializer.Serialize(_collections, JsonOptions));
		File.WriteAllText(_itemsPath, JsonSerializer.Serialize(_items, JsonOptions));
	}

	static T? Read<T>(string path)
	{
		if (!File.Exists(path))
		{
			return default;
		}

		return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions);
	}

	void DeleteImages(IEnumerable<ValuedItem> items)
	{
		foreach (var item in items)
		{
			DeletePhoto(item.ImageFileName);
			if (item.HasBox)
			{
				DeletePhoto(item.BoxImageFileName);
			}
		}
	}
}
