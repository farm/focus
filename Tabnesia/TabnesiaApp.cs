using Android.Runtime;

namespace Tabnesia;

[Application]
public class TabnesiaApp : Application
{
    public TabnesiaApp(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer) { }

    public override void OnCreate()
    {
        base.OnCreate();
        AppLog.Sink = (level, message) =>
        {
            if (level == LogLevel.Warn)
                Android.Util.Log.Warn("Tabnesia", message);
            else
                Android.Util.Log.Info("Tabnesia", message);
        };
#if DEBUG
        const bool allowTestSession = true;
#else
        const bool allowTestSession = false;
#endif
        AppEnvironment.Init(FilesDir!.AbsolutePath, allowTestSession); // test session or not, before kept tabs or settings are read
        // Nothing survives a launch: if the last session was killed rather than
        // closed, its WebView profile is still on disk. Remove it before any
        // WebView loads in this process.
        DataWiper.WipeDisk(this);
    }
}
