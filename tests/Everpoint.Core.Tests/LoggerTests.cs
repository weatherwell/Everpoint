using Everpoint.Core.Exceptions;
using Everpoint.Core.Services;

namespace Everpoint.Core.Tests;

[Collection(nameof(LoggerTests))] // Logger is static: don't run these in parallel with each other
public class LoggerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "everpoint-tests-" + Guid.NewGuid());
    private readonly string _previous = Logger.FilePath;

    public LoggerTests() => Logger.FilePath = Path.Combine(_dir, "Logger.txt");

    public void Dispose()
    {
        Logger.FilePath = _previous;
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Writes_levels_and_creates_folder()
    {
        Logger.Info("built Am7");
        Logger.Warn("careful");
        Logger.Error("boom", new InvalidNoteException("Unknown note \"H\""));

        var lines = File.ReadAllLines(Logger.FilePath);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} \[INFO \] built Am7$", lines[0]);
        Assert.Contains("[WARN ] careful", lines[1]);
        Assert.Contains("[ERROR] boom | InvalidNoteException: Unknown note \"H\"", lines[2]);
    }

    [Fact]
    public void Unwritable_path_does_not_throw()
    {
        Logger.FilePath = "/dev/null/nope/Logger.txt";
        Logger.Info("ignored");
    }
}
