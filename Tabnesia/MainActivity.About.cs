using Android.Graphics;
using Android.Text;
using Android.Text.Style;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace Tabnesia;

// The About page, opened from the last row of Settings: what Tabnesia is (as on its Google Play
// listing), its privacy policy, source code, license, and the open source parts it is made of.
// Links open in a new tab. Back returns to Settings.
public partial class MainActivity
{
    const string RepoUrl = "https://github.com/farm/focus";
    const string IssuesUrl = RepoUrl + "/issues";
    const string PrivacyPolicyUrl = RepoUrl + "/blob/main/store/privacy-policy.md";
    const string LicenseUrl = RepoUrl + "/blob/main/LICENSE";

    /// <summary>A part Tabnesia is built from or ships: name, what it does, its license and where that is.</summary>
    record Component(int Name, int What, string License, string LicenseUrl);

    static readonly Component[] Components =
    {
        new(Resource.String.about_component_dotnet, Resource.String.about_component_dotnet_what,
            "MIT", "https://github.com/dotnet/android/blob/main/LICENSE.TXT"),
        new(Resource.String.about_component_easylist, Resource.String.about_component_easylist_what,
            "GPLv3 or CC BY-SA 3.0", "https://easylist.to/pages/licence.html"),
        new(Resource.String.about_component_ghost, Resource.String.about_component_ghost_what,
            "CC BY 3.0", "https://thenounproject.com/icon/ghost-215178/"),
        new(Resource.String.about_component_webview, Resource.String.about_component_webview_what,
            "BSD and others", "https://chromium.googlesource.com/chromium/src/+/main/LICENSE"),
    };

    View aboutScreen = null!;
    TextView aboutTitle = null!;
    LinearLayout aboutContent = null!;
    TextView aboutRowTitle = null!;
    TextView aboutRowSummary = null!;

    bool AboutVisible => aboutScreen.Visibility == ViewStates.Visible;

    /// <summary>This build's version, e.g. 2026.12.12.83, or 2026.12.12.83-dev for a Debug build (Tabnesia.csproj).</summary>
    static string AppVersion =>
        typeof(MainActivity).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
        ?? typeof(MainActivity).Assembly.GetName().Version?.ToString() ?? "";

    void SetUpAbout()
    {
        aboutScreen = FindViewById(Resource.Id.about_screen)!;
        aboutTitle = FindViewById<TextView>(Resource.Id.about_title)!;
        aboutContent = FindViewById<LinearLayout>(Resource.Id.about_content)!;
        aboutRowTitle = FindViewById<TextView>(Resource.Id.setting_about_title)!;
        aboutRowSummary = FindViewById<TextView>(Resource.Id.setting_about_summary)!;
        aboutRowSummary.Text = GetString(Resource.String.setting_about_summary, new Java.Lang.String(AppVersion));
        settingsHeaders = settingsHeaders.Append(FindViewById<TextView>(Resource.Id.settings_header_about)!).ToArray();
        FindViewById(Resource.Id.setting_about)!.Click += (_, _) => ShowAbout();
    }

    void ShowAbout()
    {
        BuildAbout();
        FindViewById(Resource.Id.about_scroll)!.ScrollTo(0, 0);
        aboutScreen.Alpha = 0f;
        aboutScreen.Visibility = ViewStates.Visible;
        aboutScreen.Animate()!.Alpha(1f).SetDuration(120).Start();
    }

    void HideAbout()
    {
        if (!AboutVisible)
            return;
        aboutScreen.Animate()!.Cancel();
        aboutScreen.Visibility = ViewStates.Gone;
    }

    /// <summary>Opens a link from the page in a new tab, leaving About and Settings.</summary>
    void OpenAboutLink(string url)
    {
        HideAbout();
        HideSettings();
        OpenTab(url, focusAddress: false, opener: Current);
    }

    /// <summary>Fills the page in the current theme's colours (rebuilt each time it opens).</summary>
    void BuildAbout()
    {
        aboutContent.RemoveAllViews();

        var name = Text(GetString(Resource.String.app_name), 28, Resource.Color.chrome_foreground, top: 8);
        name.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        aboutContent.AddView(name);
        aboutContent.AddView(Text(GetString(Resource.String.about_version, new Java.Lang.String(AppVersion)), 14, Resource.Color.chrome_hint, top: 2));
        aboutContent.AddView(Text(GetString(Resource.String.about_tagline), 18, Resource.Color.chrome_foreground, top: 20));
        aboutContent.AddView(Body(Resource.String.about_description));
        aboutContent.AddView(Body(Resource.String.about_features));

        Header(Resource.String.about_privacy);
        aboutContent.AddView(Body(Resource.String.about_privacy_collect));
        aboutContent.AddView(Body(Resource.String.about_privacy_phone));
        aboutContent.AddView(Body(Resource.String.about_privacy_others));
        aboutContent.AddView(Link(GetString(Resource.String.about_privacy_link), PrivacyPolicyUrl));

        Header(Resource.String.about_source);
        aboutContent.AddView(Body(Resource.String.about_source_text));
        aboutContent.AddView(Link(GetString(Resource.String.about_source_link), RepoUrl));
        aboutContent.AddView(Link(GetString(Resource.String.about_issues_link), IssuesUrl));

        Header(Resource.String.about_license);
        aboutContent.AddView(Body(Resource.String.about_license_text));
        aboutContent.AddView(Link(GetString(Resource.String.about_license_link), LicenseUrl));

        Header(Resource.String.about_components);
        foreach (var c in Components)
        {
            aboutContent.AddView(Text(GetString(c.Name), 16, Resource.Color.chrome_foreground, top: 14));
            aboutContent.AddView(Text(GetString(c.What), 14, Resource.Color.chrome_hint, top: 2));
            aboutContent.AddView(Link(c.License, c.LicenseUrl, top: 0, size: 14));
        }
    }

    void Header(int text)
    {
        var header = Text(GetString(text), 14, Resource.Color.accent, top: 32);
        header.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        aboutContent.AddView(header);
    }

    TextView Body(int text) => Text(GetString(text), 15, Resource.Color.chrome_foreground, top: 12);

    /// <summary>
    /// A line that opens a page in a new tab, in the accent colour and underlined. The whole
    /// view is the button, as wide as its text and at least 48dp tall, so a tap beside the
    /// words doesn't miss and TalkBack reads it as one button.
    /// </summary>
    TextView Link(string label, string url, int top = 4, float size = 15)
    {
        var density = Resources!.DisplayMetrics!.Density;
        var view = Text("", size, Resource.Color.accent, top);
        var text = new SpannableString(label);
        text.SetSpan(new UnderlineSpan(), 0, label.Length, SpanTypes.ExclusiveExclusive);
        view.TextFormatted = text;
        view.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = (int)(top * density),
        };
        view.SetMinHeight((int)(48 * density));
        view.Gravity = GravityFlags.CenterVertical;
        view.Clickable = true;
        view.Focusable = true;
        var ripple = new TypedValue();
        Theme!.ResolveAttribute(Android.Resource.Attribute.SelectableItemBackground, ripple, true);
        view.SetBackgroundResource(ripple.ResourceId);
        view.Click += (_, _) => OpenAboutLink(url);
        return view;
    }

    TextView Text(string text, float size, int color, int top)
    {
        var density = Resources!.DisplayMetrics!.Density;
        var view = new TextView(this) { Text = text };
        view.SetTextSize(ComplexUnitType.Sp, size);
        view.SetTextColor(new Color(GetColor(color)));
        view.SetLineSpacing(0, 1.15f);
        view.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = (int)(top * density),
        };
        return view;
    }

    void ApplyAboutColors()
    {
        var chrome = new Color(GetColor(Resource.Color.chrome_background));
        aboutScreen.SetBackgroundColor(chrome);
        aboutTitle.SetTextColor(new Color(GetColor(Resource.Color.chrome_hint)));
        aboutRowTitle.SetTextColor(new Color(GetColor(Resource.Color.chrome_foreground)));
        aboutRowSummary.SetTextColor(new Color(GetColor(Resource.Color.chrome_hint)));
        if (AboutVisible)
            BuildAbout();
    }
}
