using Qaltiq.Core;

namespace Qaltiq.Core.Tests;

public sealed class WorkspaceTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("qaltiq-test-").FullName;
    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void EditsHistoryInPlaceAndSupportsUndoRedo()
    {
        var session = new CalculatorSession(WorkspaceData.Empty());
        var settings = new CalculationSettings(AngleUnit.Rad, 12, 123);
        var first = session.Record("2 + 2", Calculator.Evaluate("2 + 2", settings), settings)!;
        Assert.Equal(settings, first.Settings);
        session.Edit(first with { Note = "budget", Favorite = true, Pinned = true });
        var edited = session.Record("2 + 4", Calculator.Evaluate("2 + 4", settings), settings, session.History[0])!;
        Assert.Equal(first.Id, edited.Id);
        Assert.Equal(first.Created, edited.Created);
        Assert.Equal("budget", edited.Note);
        Assert.True(edited.Favorite && edited.Pinned);
        Assert.Equal("6", Assert.Single(session.History).Result);
        session.Undo();
        Assert.Equal("4", Assert.Single(session.History).Result);
        session.Redo();
        Assert.Equal("6", Assert.Single(session.History).Result);
        session.Duplicate(edited);
        Assert.Equal(2, session.History.Count);
        session.Remove(session.History.Select(e => e.Id).ToHashSet());
        Assert.Empty(session.History);
        session.Undo();
        Assert.Equal(2, session.History.Count);
    }

    [Fact]
    public void PersistsWorkspaceAndRecoversLastValidBackup()
    {
        var path = Path.Combine(directory, "workspace.json");
        var session = new CalculatorSession(WorkspaceData.Empty());
        session.Settings = session.Settings with { Language = "en", Theme = "midnight", Angle = AngleUnit.Grad };
        Assert.True(session.StoreMemory(null, "4.5", 's'));
        var memoryId = Assert.Single(session.Memory).Id;
        Assert.True(session.StoreMemory(memoryId, "0.5", '+'));
        Assert.True(session.StoreMemory(memoryId, "0.1", '-'));
        session.Memory[0] = session.Memory[0] with { Name = "Total" };
        var options = new CalculationSettings();
        var entry = session.Record("2+1", Calculator.Evaluate("2+1"), options);
        WorkspaceFiles.Save(path, session.Snapshot());
        var loaded = WorkspaceFiles.Load(path, out var warning);
        Assert.Null(warning);
        Assert.Equal(session.Settings, loaded.Settings);
        Assert.Equal("4.9", Assert.Single(loaded.Memory).Value);
        Assert.Equal("Total", loaded.Memory[0].Name);
        Assert.Equal(entry, Assert.Single(loaded.History));

        session.Settings = session.Settings with { Language = "fr" };
        WorkspaceFiles.Save(path, session.Snapshot());
        File.WriteAllText(path, "{\"version\":2}");
        loaded = WorkspaceFiles.Load(path, out warning);
        Assert.Equal("recovered", warning);
        Assert.Equal("en", loaded.Settings.Language);
        File.WriteAllText(path + ".bak", "broken");
        Assert.Empty(WorkspaceFiles.Load(path, out warning).History);
        Assert.Equal("recoveryFailed", warning);
        Assert.Equal("broken", File.ReadAllText(path + ".bak"));
    }

    [Fact]
    public void ImportRoundTripsAndEscapesSpreadsheetFormulas()
    {
        var session = new CalculatorSession(WorkspaceData.Empty());
        var options = new CalculationSettings(RandomSeed: 47);
        var entry = session.Record("-2+rand()", Calculator.Evaluate("-2+rand()", options), options)!;
        session.Edit(entry with { Note = " =WEBSERVICE(\"example\")\nsecond line" });
        var json = Path.Combine(directory, "history.json");
        WorkspaceFiles.ExportHistory(json, session.History);
        var restored = new CalculatorSession(WorkspaceData.Empty());
        restored.Import(WorkspaceFiles.ImportHistory(json));
        restored.Import(WorkspaceFiles.ImportHistory(json));
        Assert.Equal(session.History[0], Assert.Single(restored.History));

        var csv = Path.Combine(directory, "history.csv");
        WorkspaceFiles.ExportHistory(csv, restored.History);
        Assert.Contains("\"'-2+rand()\"", File.ReadAllText(csv));
        Assert.Contains("\"' =WEBSERVICE(\"\"example\"\")\nsecond line\"", File.ReadAllText(csv));
        var txt = Path.Combine(directory, "history.txt");
        WorkspaceFiles.ExportHistory(txt, restored.History);
        Assert.Contains(entry.Result, File.ReadAllText(txt));

        File.WriteAllText(json, "[null]");
        Assert.Throws<InvalidDataException>(() => WorkspaceFiles.ImportHistory(json));
        var settings = Path.Combine(directory, "settings.json");
        WorkspaceFiles.ExportPreferences(settings, session.Settings);
        Assert.Equal(session.Settings, WorkspaceFiles.ImportPreferences(settings));
        File.WriteAllText(settings, "{\"Theme\":\"purple\",\"Precision\":19}");
        Assert.Throws<InvalidDataException>(() => WorkspaceFiles.ImportPreferences(settings));
    }

    [Fact]
    public void DisablingPersistenceRemovesPreviousBackupCopies()
    {
        var path = Path.Combine(directory, "workspace.json");
        var session = new CalculatorSession(WorkspaceData.Empty());
        Assert.True(session.StoreMemory(null, "7", 's'));
        WorkspaceFiles.Save(path, session.Snapshot());
        WorkspaceFiles.Save(path, session.Snapshot());
        Assert.True(File.Exists(path + ".bak"));
        session.Settings = session.Settings with { SaveMemory = false, SaveHistory = false };
        WorkspaceFiles.Save(path, session.Snapshot());
        Assert.False(File.Exists(path + ".bak"));
        Assert.Empty(WorkspaceFiles.Load(path, out _).Memory);
        Assert.Null(session.Record("1", Calculator.Evaluate("1"), new()));
        Assert.Single(session.Memory);
    }
}
