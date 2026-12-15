using System.Text.Json;
using Weightless.Artifacts;

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; cancel.Cancel(); };
var json = args.Contains("--json", StringComparer.Ordinal);
try
{
    switch (args)
    {
        case ["preflight", var scope]:
            return ShowArtifact(Capture.Freeze(Capture.ReadScope(scope), Directory.GetCurrentDirectory(), cancel.Token), true);
        case ["pack" or "render" or "import-pilot", var input, .. var options]:
            return Publish(args[0], input, options);
        case ["verify" or "inspect", var input]:
        case ["verify" or "inspect", var inputJson, "--json"]:
            var verified = Publication.Read(args[1]);
            return Show(verified, args[0] == "inspect");
        case ["unpack" or "archive", var input, "--output", var output]:
            var artifact = Publication.Read(input).Artifact;
            if (args[0] == "unpack") artifact.Extract(output, cancel.Token);
            else artifact.SaveArchive(output, cancel.Token);
            return ShowArtifact(artifact, false);
        case ["view", var input]:
            var result = Publication.Read(input);
            Console.WriteLine("Open the verified HTML in your browser or pass it to Weightless.Viewer on Windows.");
            return Show(result, false);
        default:
            Console.Error.WriteLine("Usage: preflight SCOPE | pack SCOPE --output HTML [--plan JSON] [--strict] [--strict-plan] | " +
                "verify HTML [--json] | inspect HTML [--json] | unpack HTML --output DIRECTORY | archive HTML --output ZIP | " +
                "render HTML --output HTML [--plan JSON] [--strict-plan] | import-pilot HTML --output HTML [--plan JSON] | view HTML");
            return 2;
    }
}
catch (ArtifactException error) { return Fail((int)error.Error, error.Message); }
catch (Exception error) when (error is JsonException or ArgumentException or FormatException or NullReferenceException)
{
    return Fail(1, "Invalid scope, plan or command data.");
}
catch (OperationCanceledException) { return Fail(6, "Operation cancelled."); }
catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
{
    return Fail(6, "Unable to complete the file or Git operation. Check input, access and destination.");
}

int Publish(string command, string input, string[] options)
{
    string? output = null;
    string? plan = null;
    var strict = false;
    var strictPlan = false;
    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--output" when output is null && i + 1 < options.Length: output = options[++i]; break;
            case "--plan" when plan is null && i + 1 < options.Length: plan = options[++i]; break;
            case "--strict" when !strict: strict = true; break;
            case "--strict-plan" when !strictPlan: strictPlan = true; break;
            default: return Fail(2, "Unknown or repeated publication option.");
        }
    }
    if (output is null) return Fail(2, "Pass --output with an unused HTML path.");
    var artifact = command switch
    {
        "pack" => Capture.Freeze(Capture.ReadScope(input), Directory.GetCurrentDirectory(), cancel.Token),
        "import-pilot" => Artifact.ImportPilot(input),
        _ => Publication.Read(input).Artifact
    };
    if (strict && !artifact.Complete) return Fail(4, "Strict publication requires complete declared evidence.");
    return Show(Publication.Write(artifact, output, plan, strictPlan, cancel.Token), false);
}

int Show(Verification result, bool inventory) => ShowArtifact(result.Artifact, inventory, result);

int ShowArtifact(Artifact artifact, bool inventory, Verification? verification = null)
{
    if (json || inventory)
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = artifact.Complete ? "valid-complete" : "valid-incomplete",
            artifact.SnapshotId, artifact.PayloadSha256, artifact.PayloadBytes, verification?.HtmlSha256,
            presentationStatus = verification?.PresentationStatus, planSha256 = verification?.PlanSha256,
            manifest = inventory ? artifact.Inspect() : null
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
    else
    {
        Console.WriteLine(artifact.Complete ? "Valid complete evidence" : "Valid incomplete evidence");
        Console.WriteLine($"Snapshot {artifact.SnapshotId}\nZIP      {artifact.PayloadSha256} ({artifact.PayloadBytes} bytes)");
        if (verification is not null)
            Console.WriteLine($"HTML     {verification.HtmlSha256}\nReading  {verification.PresentationStatus}");
    }
    return artifact.Complete ? 0 : 5;
}

int Fail(int code, string message)
{
    if (json) Console.WriteLine(JsonSerializer.Serialize(new { status = "error", exitCode = code, diagnostic = message }));
    else Console.Error.WriteLine(message);
    return code;
}
