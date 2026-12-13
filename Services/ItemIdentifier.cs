using System.Runtime.InteropServices;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed class ItemIdentifier
{
	public async Task<PhotoObservation> ReadPhotoAsync(string imagePath, CancellationToken cancellationToken)
	{
		return await Task.Run(() => ReadPhoto(imagePath), cancellationToken);
	}

	/// <summary>
	/// Names the item. When there is a box photo, the model sees the box first and the item second,
	/// and text read from the box comes ahead of text read from the item.
	/// Further pages of the same item, such as a coin album, follow the first photo.
	/// </summary>
	public async Task<IdentityDraft> IdentifyAsync(
		string collectionName,
		string hint,
		string guide,
		string imagePath,
		PhotoObservation observation,
		string? boxImagePath,
		PhotoObservation boxObservation,
		IReadOnlyList<PagePhoto> extraPages,
		CancellationToken cancellationToken)
	{
		var extraPaths = string.Join('\n', extraPages.Select(page => page.Path));
		var extraText = string.Join('\u001e', extraPages.Select(page => page.Text));
		var json = await Task.Run(
			() => IdentifyNative(
				collectionName,
				hint,
				imagePath,
				observation.Text,
				boxImagePath ?? string.Empty,
				boxObservation.Text,
				guide,
				extraPaths,
				extraText),
			cancellationToken);
		var pageText = string.Join('\n', new[] { observation.Text }.Concat(extraPages.Select(page => page.Text)));
		var text = IdentityDraft.JoinText(boxObservation.Text, pageText);
		if (string.IsNullOrWhiteSpace(json))
		{
			return IdentityDraft.FromOcr(collectionName, hint, text);
		}

		return IdentityDraft.ParseModelJson(json, collectionName, hint, text);
	}

	/// <summary>A second on-device pass that writes the coin note from facts already gathered. Null when the model is off.</summary>
	public async Task<string?> DescribeCoinAsync(string facts, CancellationToken cancellationToken)
	{
		var json = await Task.Run(() => CoinNoteNative(facts), cancellationToken);
		return CoinAdvice.NoteFromModelJson(json);
	}

	static string? IdentifyNative(
		string collection,
		string hint,
		string imagePath,
		string ocr,
		string boxImagePath,
		string boxOcr,
		string guide,
		string extraPaths,
		string extraOcr)
	{
#if IOS
		return OnDeviceModel.Identify(collection, hint, imagePath, ocr, boxImagePath, boxOcr, guide, extraPaths, extraOcr);
#else
		return null;
#endif
	}

	static string? CoinNoteNative(string facts)
	{
#if IOS
		return OnDeviceModel.CoinNote(facts);
#else
		return null;
#endif
	}

	static PhotoObservation ReadPhoto(string imagePath)
	{
#if IOS || MACCATALYST
		return ApplePhotoReader.Read(imagePath);
#else
		return new PhotoObservation(string.Empty);
#endif
	}
}

public readonly record struct PhotoObservation(string Text);

public readonly record struct PagePhoto(string Path, string Text);

#if IOS
static class OnDeviceModel
{
	public static string? Identify(
		string collection,
		string hint,
		string imagePath,
		string ocr,
		string boxImagePath,
		string boxOcr,
		string guide,
		string extraPaths,
		string extraOcr)
	{
		var pointer = vf_identify_json(collection, hint, imagePath, ocr, boxImagePath, boxOcr, guide, extraPaths, extraOcr);
		return Read(pointer);
	}

	public static string? CoinNote(string facts)
	{
		var pointer = vf_coin_note_json(facts);
		return Read(pointer);
	}

	static string? Read(IntPtr pointer)
	{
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
	}

	[DllImport("__Internal", EntryPoint = "vf_identify_json")]
	static extern IntPtr vf_identify_json(
		[MarshalAs(UnmanagedType.LPUTF8Str)] string collection,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string hint,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string imagePath,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string ocr,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string boxImagePath,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string boxOcr,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string guide,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string extraPaths,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string extraOcr);

	[DllImport("__Internal", EntryPoint = "vf_coin_note_json")]
	static extern IntPtr vf_coin_note_json([MarshalAs(UnmanagedType.LPUTF8Str)] string facts);

	[DllImport("__Internal", EntryPoint = "vf_free")]
	static extern void vf_free(IntPtr pointer);
}
#endif

#if IOS || MACCATALYST
static class ApplePhotoReader
{
	public static PhotoObservation Read(string imagePath)
	{
		try
		{
			using var request = new Vision.VNRecognizeTextRequest(null);
			request.RecognitionLevel = Vision.VNRequestTextRecognitionLevel.Accurate;
			request.UsesLanguageCorrection = true;
			using var url = Foundation.NSUrl.FromFilename(imagePath);
			using var handler = new Vision.VNImageRequestHandler(url, new Foundation.NSDictionary());
			handler.Perform([request], out var error);
			if (error is not null)
			{
				return new PhotoObservation(string.Empty);
			}

			var lines = new List<string>();
			var results = request.GetResults<Vision.VNRecognizedTextObservation>();
			if (results is null)
			{
				return new PhotoObservation(string.Empty);
			}

			foreach (var observation in results)
			{
				var candidates = observation.TopCandidates(1);
				if (candidates.Length > 0 && !string.IsNullOrWhiteSpace(candidates[0].String))
				{
					lines.Add(candidates[0].String.Trim());
				}
			}

			return new PhotoObservation(string.Join('\n', lines));
		}
		catch (Exception)
		{
			return new PhotoObservation(string.Empty);
		}
	}
}
#endif
