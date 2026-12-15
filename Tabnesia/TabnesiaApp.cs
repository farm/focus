using Android.Runtime;

namespace Tabnesia;

[Application]
public class TabnesiaApp : Application
{
    public TabnesiaApp(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer) { }

    public override void OnCreate()
    {
        base.OnCreate();
        AppEnvironment.Init(this); // test session or not, before kept tabs or settings are read
        // Nothing survives a launch: if the last session was killed rather than
        // closed, its WebView profile is still on disk. Remove it before any
        // WebView loads in this process.
        DataWiper.WipeDisk(this);
    }
}
