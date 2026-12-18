using System.Diagnostics;

namespace Tabnesia.UITests;

static class Wait
{
    /// <summary>Checks until it holds, and fails the test with what it was waiting for if it never does.</summary>
    public static void Until(Func<bool> condition, string what, double seconds = 10)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed.TotalSeconds > seconds)
                Assert.Fail($"Waited {seconds:0} s for {what}");
            Thread.Sleep(100);
        }
    }

    /// <summary>Like <see cref="Until"/> for a value, and the failure shows what it was instead.</summary>
    public static void For<T>(Func<T> actual, T expected, string what, double seconds = 10)
    {
        var clock = Stopwatch.StartNew();
        T value;
        while (!EqualityComparer<T>.Default.Equals(value = actual(), expected))
        {
            if (clock.Elapsed.TotalSeconds > seconds)
                Assert.That(value, Is.EqualTo(expected), $"{what}, after waiting {seconds:0} s");
            Thread.Sleep(100);
        }
    }
}
