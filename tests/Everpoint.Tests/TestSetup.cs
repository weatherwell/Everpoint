using System.Globalization;
using System.Runtime.CompilerServices;
using Everpoint.Core.Services;

// Logger is static and some tests point it at their own file, so test classes run one at a time.
// The whole suite still takes well under a second.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Everpoint.Tests;

internal static class TestSetup
{
    /// <summary>Keeps test runs out of the real Logger.txt; texts are checked in English whatever the machine's language.</summary>
    [ModuleInitializer]
    internal static void Init()
    {
        Logger.FilePath = Path.Combine(Path.GetTempPath(), "everpoint-tests", "Logger.txt");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = new CultureInfo("en");
    }
}
