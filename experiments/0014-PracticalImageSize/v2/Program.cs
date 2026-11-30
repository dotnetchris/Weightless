using System.Diagnostics;
using System.Text.Json;
using Weightless;

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
if (args is ["--replay", var directory])
{
    var replay = Replay.Run(directory);
    Console.WriteLine(JsonSerializer.Serialize(replay, json));
    return replay.ChecksPassed ? 0 : 1;
}

return LabRun.Run(args, "practical-image-size", 2, (seed, staging) =>
{
    try
    {
        var guardImport = Images.Stage(seed, staging);
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true
        };
        start.ArgumentList.Add(typeof(Program).Assembly.Location);
        start.ArgumentList.Add("--replay");
        start.ArgumentList.Add(staging);
        using var child = Process.Start(start) ?? throw new IOException("Could not start the fresh replay process.");
        var output = child.StandardOutput.ReadToEnd();
        child.WaitForExit();
        if (output.Length == 0)
            throw new InvalidDataException($"Fresh replay exited {child.ExitCode} without a result.");
        var replay = JsonSerializer.Deserialize<LabFinding>(output, json)
            ?? throw new InvalidDataException("Fresh replay returned an empty result.");
        GraphValidation.Require(child.ExitCode == (replay.ChecksPassed ? 0 : 1), "Fresh replay exit status disagrees with its result.");
        return replay with
        {
            Evidence = new
            {
                startRevision = "bad4eff",
                predecessor = "practical-image-size/v1",
                replay = "dotnet run -c Release --project experiments/0014-PracticalImageSize/v2 -- artifacts/labs",
                guardImport,
                freshProcess = true,
                result = replay.Evidence
            }
        };
    }
    catch (Exception error) when (error is InvalidDataException or IOException or JsonException)
    {
        return new(Replay.Claim, "failed", false, new { firstDiscrepancy = error.Message });
    }
});
