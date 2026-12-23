using System.IO;
using System.Text.Json;
using RazerTaskbarBattery.Widget;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public sealed class WidgetSettingsTests : IDisposable
{
    private readonly string _file = Path.GetTempFileName();

    public void Dispose() => File.Delete(_file);

    [Theory]
    [InlineData("""{ "Label": "Mouse" }""", true)] // file from an older version
    [InlineData("""{ "ShowPercentage": true }""", true)]
    [InlineData("""{ "ShowPercentage": false }""", false)]
    public void Percentage_is_shown_unless_turned_off(string json, bool shown) =>
        Assert.Equal(shown, JsonSerializer.Deserialize<WidgetSettings>(json)!.ShowPercentage);

    [Fact]
    public void A_saved_change_is_noticed_once_and_only_when_the_file_is_complete()
    {
        var change = new FileChange(_file);
        Assert.False(change.Check());

        File.WriteAllText(_file, "{ half");
        Assert.False(change.Check()); // just changed: wait
        File.WriteAllText(_file, "{ complete }");
        Assert.False(change.Check()); // still changing
        Assert.True(change.Check());
        Assert.False(change.Check());

        File.Delete(_file);
        Assert.False(change.Check());
        Assert.True(change.Check());
        Assert.False(change.Check());
    }

    [Theory]
    [InlineData("{ \"Label\": ")]
    [InlineData("{ \"PollIntervalSeconds\": \"often\" }")]
    [InlineData("null")]
    public void A_mistake_in_a_changed_file_is_reported(string content)
    {
        var errors = new List<string>();
        File.WriteAllText(_file, content);
        Assert.Null(WidgetSettings.TryRead(_file, errors.Add));
        Assert.Single(errors);
        Assert.Equal(content, File.ReadAllText(_file));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(10, 10)]
    [InlineData(int.MaxValue, 3600)]
    public void Poll_interval_stays_reasonable(int seconds, int expected) =>
        Assert.Equal(expected, new WidgetSettings { PollIntervalSeconds = seconds }.PollInterval.TotalSeconds);

    [Fact]
    public void New_settings_are_added_to_an_older_file()
    {
        File.WriteAllText(_file, """{ "Label": "Mäuschen", "PollIntervalSeconds": 7, "Own": [1], }""");
        WidgetSettings.AddMissing(_file, Assert.Fail);

        string text = File.ReadAllText(_file);
        Assert.Contains("\"ShowPercentage\": true", text);
        Assert.Contains("\"Placement\": \"LeftOfWidgets\"", text);
        Assert.Contains("\"Label\": \"Mäuschen\"", text);
        Assert.Contains("\"PollIntervalSeconds\": 7", text);
        Assert.Contains("\"Own\"", text);
        Assert.DoesNotContain("\"PollInterval\"", text);

        WidgetSettings.AddMissing(_file, Assert.Fail);
        Assert.Equal(text, File.ReadAllText(_file));
    }

    [Theory]
    [InlineData("{ \"Label\": \"Mouse\" /* mine */ }")]
    [InlineData("{ \"Label\": ")]
    [InlineData("[]")]
    public void Files_with_comments_or_mistakes_are_not_rewritten(string content)
    {
        File.WriteAllText(_file, content);
        WidgetSettings.AddMissing(_file, Assert.Fail);
        Assert.Equal(content, File.ReadAllText(_file));
    }
}
