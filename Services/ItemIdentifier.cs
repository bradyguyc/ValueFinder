using System.Runtime.InteropServices;
using ValueFinder.Models;

namespace ValueFinder.Services;

public sealed class ItemIdentifier
{
	public async Task<PhotoObservation> ReadPhotoAsync(string imagePath, CancellationToken cancellationToken)
	{
		return await Task.Run(() => ReadPhoto(imagePath), cancellationToken);
	}

	public async Task<IdentityDraft> IdentifyAsync(
		string collectionName,
		string hint,
		string imagePath,
		PhotoObservation observation,
		CancellationToken cancellationToken)
	{
		var json = await Task.Run(
			() => IdentifyNative(collectionName, hint, imagePath, observation.Text),
			cancellationToken);
		if (string.IsNullOrWhiteSpace(json))
		{
			return IdentityDraft.FromOcr(collectionName, hint, observation.Text);
		}

		return IdentityDraft.ParseModelJson(json, collectionName, hint, observation.Text);
	}

	static string? IdentifyNative(string collection, string hint, string imagePath, string ocr)
	{
#if IOS
		return OnDeviceModel.Identify(collection, hint, imagePath, ocr);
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

#if IOS
static class OnDeviceModel
{
	public static string? Identify(string collection, string hint, string imagePath, string ocr)
	{
		var pointer = vf_identify_json(collection, hint, imagePath, ocr);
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
		[MarshalAs(UnmanagedType.LPUTF8Str)] string ocr);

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
