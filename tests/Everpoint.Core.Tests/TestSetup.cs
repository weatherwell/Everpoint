using System.Runtime.CompilerServices;
using Everpoint.Core.Services;

namespace Everpoint.Core.Tests;

internal static class TestSetup
{
    /// <summary>Keeps test runs out of the real Logger.txt.</summary>
    [ModuleInitializer]
    internal static void Init() =>
        Logger.FilePath = Path.Combine(Path.GetTempPath(), "everpoint-tests", "Logger.txt");
}
