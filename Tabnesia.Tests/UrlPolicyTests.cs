namespace Tabnesia.Tests;

public class UrlPolicyTests
{
    //        scheme        web    in tab new tab
    [TestCase("https",      true,  true,  true)]
    [TestCase("HTTP",       true,  true,  true)]
    [TestCase("about",      false, true,  true)]
    [TestCase("data",       false, true,  true)]
    [TestCase("blob",       false, true,  false)]
    [TestCase("javascript", false, true,  false)]
    [TestCase("mailto",     false, false, false)]
    [TestCase("intent",     false, false, false)]
    [TestCase("file",       false, false, false)]
    [TestCase(null,         false, true,  false)]
    public void Schemes(string? scheme, bool web, bool inTab, bool newTab)
    {
        Assert.Multiple(() =>
        {
            Assert.That(UrlPolicy.IsWeb(scheme), Is.EqualTo(web));
            Assert.That(UrlPolicy.StaysInTab(scheme), Is.EqualTo(inTab));
            Assert.That(UrlPolicy.OpensInNewTab(scheme), Is.EqualTo(newTab));
        });
    }
}
