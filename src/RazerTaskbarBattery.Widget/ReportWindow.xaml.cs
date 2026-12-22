using System.Runtime.InteropServices;
using System.Windows;
using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Service;
using RazerTaskbarBattery.Service.Diagnostics;

namespace RazerTaskbarBattery.Widget;

/// <summary>Guides the user through testing a device (receiver, then cable) and shows the text for a GitHub issue.</summary>
public partial class ReportWindow : Window
{
    private enum Stage { Receiver, Cable, Done }

    private readonly BatteryPollingService _service;
    private readonly DeviceCatalog _catalog;
    private readonly LogSink _log;
    private ReportStep? _receiver;
    private ReportStep? _cable;
    private Stage _stage;

    public ReportWindow(BatteryPollingService service, DeviceCatalog catalog, LogSink log)
    {
        _service = service;
        _catalog = catalog;
        _log = log;
        InitializeComponent();
        Show(Stage.Receiver);
    }

    private void Show(Stage stage)
    {
        _stage = stage;
        SkipButton.Visibility = stage == Stage.Cable ? Visibility.Visible : Visibility.Collapsed;
        SkipButton.Content = "It has no cable";
        ReportText.Visibility = stage == Stage.Done ? Visibility.Visible : Visibility.Collapsed;
        Result.Text = stage == Stage.Cable ? _receiver?.Summary : "";
        switch (stage)
        {
            case Stage.Receiver:
                Heading.Text = "Step 1 of 2: receiver";
                Message.Text = "Unplug the charging cable, use the device through its receiver, and move it to wake it up.\n\n"
                    + "The test only asks for battery level and charging status. It changes nothing on the device.";
                PrimaryButton.Content = "Test";
                break;
            case Stage.Cable:
                Heading.Text = "Step 2 of 2: cable";
                Message.Text = "Now plug in the charging cable.";
                PrimaryButton.Content = "Test with cable";
                break;
            case Stage.Done:
                Heading.Text = "Your report";
                Message.Text = "Copy this text into a \"Device report\" issue on the project's GitHub page. "
                    + "It contains no user name, device paths or serial numbers.";
                ReportText.Text = DeviceReport.Format(new[] { _receiver, _cable }.OfType<ReportStep>().ToList());
                PrimaryButton.Content = "Copy text";
                break;
        }
    }

    private void ShowNext() => Show(_stage == Stage.Receiver ? Stage.Cable : Stage.Done);

    private async void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (_stage == Stage.Done)
        {
            Copy();
            return;
        }

        PrimaryButton.IsEnabled = SkipButton.IsEnabled = false;
        Result.Text = "Testing, this can take up to a minute…";
        try
        {
            // Exclusive: normal polling waits, so its answers cannot mix with the test.
            ReportStep step = _stage == Stage.Receiver
                ? _receiver = await _service.RunExclusiveAsync(ct => DeviceReport.TestReceiver(_catalog, _log, ct))
                : _cable = await _service.RunExclusiveAsync(ct => DeviceReport.TestCable(_receiver!, _catalog, _log, ct));
            if (step.Problem is null) ShowNext();
            else OfferRetry(step.Problem);
        }
        catch (OperationCanceledException) { /* the widget is closing */ }
        catch (Exception ex)
        {
            _log(LogLevel.Error, $"Device report failed: {ex}");
            Result.Text = $"The test failed: {ex.Message}";
        }
        finally
        {
            PrimaryButton.IsEnabled = SkipButton.IsEnabled = true;
        }
    }

    private void OfferRetry(string problem)
    {
        Result.Text = problem;
        PrimaryButton.Content = "Test again";
        SkipButton.Content = "Continue anyway";
        SkipButton.Visibility = Visibility.Visible;
    }

    private void Copy()
    {
        try
        {
            Clipboard.SetText(ReportText.Text);
            PrimaryButton.Content = "Copied";
        }
        catch (COMException) // another program is using the clipboard
        {
            ReportText.Focus();
            ReportText.SelectAll();
            Message.Text = "The clipboard is busy. The text is selected: press Ctrl+C to copy it.";
        }
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => ShowNext();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
