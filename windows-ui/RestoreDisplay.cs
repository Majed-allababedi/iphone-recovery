using System.Globalization;
using System.Text.RegularExpressions;

static class RestoreDisplay
{
    // The pinned engine's -P callbacks emit a detailed phase sample and rounded
    // transfer snapshots. The latter are not diagnostic log messages.
    static readonly Regex PhaseSample = new(@"^progress: ([0-9]+) ([01]\.[0-9]+)$");
    static readonly Regex TransferSample = new(@"^(?:Uploading|Downloading|Extracting|Verifying|[A-Za-z0-9]+,[A-Za-z0-9]+): {3}[01]\.[0-9]$");

    public static bool IsTransferSample(string line) => TransferSample.IsMatch(line);

    public static (string Phase, int Percent)? ParseProgress(string line)
    {
        var match = PhaseSample.Match(line);
        if (!match.Success || !decimal.TryParse(match.Groups[2].Value, NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var fraction) || fraction > 1) return null;
        var phase = match.Groups[1].Value switch
        {
            "0" => "Detecting device and firmware",
            "1" => "Preparing update",
            "2" => "Sending filesystem",
            "3" => "Verifying filesystem",
            "4" => "Installing firmware",
            "5" => "Installing baseband",
            "6" => "Updating device components",
            "7" => "Sending restore image",
            var step => $"Engine step {step}"
        };
        return (phase, (int)(fraction * 100));
    }
}
