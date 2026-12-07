namespace ValueFinder.Services;

static class BackgroundLease
{
	public static IDisposable Acquire()
	{
#if IOS
		return new IosLease();
#else
		return Noop.Instance;
#endif
	}

	sealed class Noop : IDisposable
	{
		public static readonly Noop Instance = new();

		public void Dispose()
		{
		}
	}

#if IOS
	sealed class IosLease : IDisposable
	{
		readonly IntPtr _id;

		public IosLease()
		{
			_id = MainThread.InvokeOnMainThreadAsync(() =>
				UIKit.UIApplication.SharedApplication.BeginBackgroundTask("valuefinder.price", () => { })).GetAwaiter().GetResult();
		}

		public void Dispose()
		{
			var id = _id;
			MainThread.BeginInvokeOnMainThread(() =>
				UIKit.UIApplication.SharedApplication.EndBackgroundTask(id));
		}
	}
#endif
}
