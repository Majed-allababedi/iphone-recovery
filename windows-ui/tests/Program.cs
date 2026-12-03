using System.Diagnostics;

var dir = Directory.GetCurrentDirectory();
const string ipsw = @"C:\iPhone data\test (1).ipsw";
ProcessStartInfo Update(string? size) => Workflow.Update(dir, "0xAA", ipsw, size);
void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
Environment.SetEnvironmentVariable("IDEVICERESTORE_CRYPTEX_SIZE_MIB", "9999");
var before = Update(null);
var after = Update("6500");
Check(before.ArgumentList.SequenceEqual(new[] { "-y", "-P", "-i", "0xAA", ipsw }), "Unexpected original update arguments");
Check(after.ArgumentList.SequenceEqual(before.ArgumentList), "Patched mode changed the original command arguments");
Check(!before.Environment.ContainsKey("IDEVICERESTORE_CRYPTEX_SIZE_MIB"), "Baseline inherited an override");
Check(after.Environment["IDEVICERESTORE_CRYPTEX_SIZE_MIB"] == "6500", "Patched mode did not pass the selected size");
Check(!before.UseShellExecute && !after.UseShellExecute, "File paths must be passed as literal arguments, not through a shell");
Check(after.FileName.EndsWith(@"patched\bin\idevicerestore.exe"), "Expected original patched engine");
Console.WriteLine("PASS: original update command, literal filenames and per-process override");

var filter = RestoreDisplay.IsTransferSample;
var progress = RestoreDisplay.ParseProgress;
Check(filter("Cryptex1,SystemOS:   0.9") && filter("Uploading:   1.0"), "Repeated transfer samples must not become log entries");
Check(!filter("ERROR:   1.0") && !filter("SpaceNeededForRestore: 6040") && !filter("Cryptex1,SystemOS:   1.0 failed"), "Diagnostic text must pass through");
Check(progress("progress: 7 0.930000") == ("Sending restore image", 93), "Expected real per-phase progress");
Check(progress("progress: 1 0.000000") == ("Preparing update", 0), "A new phase reports its own percentage");
Check(progress("progress: 7 1.000000")?.Percent == 100 && progress("progress: 7 NaN") is null &&
    progress("progress: 7 1.100000") is null, "Only valid phase percentages are accepted");
Console.WriteLine("PASS: progress samples move to phase display without hiding diagnostics");
if (args.Length == 2)
{
    var lines = File.ReadAllLines(args[1]);
    var samples = lines.Count(filter);
    Check(samples >= 15000 && lines.Any(line => progress(line)?.Percent == 93) &&
        lines.Where(line => !filter(line) && progress(line) is null).Contains("Status: Restore Finished"), "Actual log replay lost progress or final status");
    Console.WriteLine($"PASS: supplied log replay filtered {samples} transfer samples and retained the native final status");
}

var python = args[0];
var fixture = Directory.CreateTempSubdirectory("recovery fixture ");
try
{
    var portableEngine = Directory.CreateDirectory(Path.Combine(fixture.FullName, "engine"));
    var portable = Workflow.Update(fixture.FullName, "0xAA", ipsw, null);
    Check(portable.FileName == Path.Combine(portableEngine.FullName, "idevicerestore.exe"), "Portable update escaped its own engine directory");
    Check(Workflow.Query(fixture.FullName).FileName == Path.Combine(portableEngine.FullName, "irecovery.exe"), "Portable query escaped its own engine directory");
    Check(portable.WorkingDirectory == fixture.FullName, "Portable logs must remain next to the application");
    const string logName = "restore_fresh.log";
    var tracked = Workflow.Update(fixture.FullName, "0xAA", ipsw, null, logName);
    Check(tracked.ArgumentList.SequenceEqual(new[] { "-y", "-P", "-i", "0xAA", "--logfile", logName, ipsw }), "Expected exact native log destination with the update options unchanged");
    Check(tracked.WorkingDirectory == fixture.FullName && !tracked.Environment.ContainsKey("IDEVICERESTORE_CRYPTEX_SIZE_MIB"), "Log capture changed baseline behavior");
    bool SuggestOverride(params string[] lines) => Workflow.ShouldSuggestOverride(lines);
    const string preallocation = "Transfer: Failed preallocation due to space. No hope in this succeeding, bailing.";
    const string checkpoint = "CHECKPOINT FAILURE:(FAILURE:100) install_splat";
    Check(SuggestOverride(preallocation, checkpoint), "Expected guidance for the targeted storage failure");
    Check(!SuggestOverride(preallocation) && !SuggestOverride(checkpoint), "Partial evidence must not recommend the override");
    Check(!SuggestOverride("Device failed to enter restore mode.") && !SuggestOverride("FAILURE:1110 space_checks"), "Earlier failures must not recommend the override");
    Check(!SuggestOverride(preallocation, checkpoint, "Status: Restore Finished"), "Completed update must not recommend another update");
    Console.WriteLine("PASS: exact baseline log destination and targeted next-step guidance");
    var image = Path.Combine(fixture.FullName, "test (1).ipsw");
    using (var zip = System.IO.Compression.ZipFile.Open(image, System.IO.Compression.ZipArchiveMode.Create))
    using (var file = new StreamWriter(zip.CreateEntry("BuildManifest.plist").Open()))
        file.Write("<plist version='1.0'><dict><key>BuildIdentities</key><array><dict><key>Info</key><dict><key>RestoreBehavior</key><string>Update</string><key>DeviceClass</key><string>test</string><key>Cryptex1,SystemOSSize</key><integer>5752</integer></dict></dict></array></dict></plist>");
    var log = Path.Combine(fixture.FullName, "restore test.log");
    File.WriteAllText(log, "Size of Cryptex1,SystemOS is 5752 MB\nSpaceNeededForRestore: 6040 MB ContainerFreeSpace: 6634 MB\n");
    foreach (var test in new[] { (Log: "", Size: "6500"), (Log: log, Size: "6496") })
    {
        using var p = Process.Start(Workflow.Suggest(dir, python, image, test.Log))!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        Check(p.ExitCode == 0 && (await stdout).TrimEnd().EndsWith("IDEVICERESTORE_CRYPTEX_SIZE_MIB=" + test.Size),
            "Unexpected original sizing helper result: " + await stderr);
    }
    Console.WriteLine("PASS: original Python helper with and without a log, using spaced file paths");
}
finally { fixture.Delete(true); }
